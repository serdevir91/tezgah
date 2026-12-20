using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Tezgah.Shared;

namespace Tezgah
{
    /// <summary>
    /// One-click MCP setup for AI clients on this PC. Each setup also writes the client's "always allow" rule for the
    /// tezgah server, so the AI does not ask for permission on every SOLIDWORKS call.
    /// Every file is backed up once (*.tezgah-yedek) before the first change.
    /// </summary>
    internal static class AiSetup
    {
        public const string ServerName = "tezgah";

        public static string BridgeExe => Path.Combine(MacroRunner.AddInDir, "Tezgah.Mcp.exe");

        private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        private static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        public static string ManualText()
        {
            string exe = BridgeExe;
            return
                "Claude Code:\r\n" +
                $"  claude mcp add --scope user {ServerName} -- \"{exe}\"\r\n" +
                "  ve %USERPROFILE%\\.claude\\settings.json > permissions.allow icine \"mcp__" + ServerName + "\"\r\n\r\n" +
                "Claude Desktop (claude_desktop_config.json > mcpServers):\r\n" +
                $"  \"{ServerName}\": {{ \"command\": \"{exe.Replace("\\", "\\\\")}\" }}\r\n\r\n" +
                "Codex (%USERPROFILE%\\.codex\\config.toml):\r\n" +
                $"  [mcp_servers.{ServerName}]\r\n  command = '{exe}'\r\n  default_tools_approval_mode = \"approve\"\r\n\r\n" +
                "Diger MCP istemcileri: stdio sunucu, komut = yukaridaki .exe, arguman yok.";
        }

        // ---------------- Claude Code ----------------

        public static string ClaudeCode(bool noPrompt)
        {
            var log = new StringBuilder();
            string claude = FindOnPath("claude");
            if (claude != null)
            {
                Run(claude, $"mcp remove --scope user {ServerName}", out _);
                int code = Run(claude, $"mcp add --scope user {ServerName} -- \"{BridgeExe}\"", out string outText);
                log.AppendLine(code == 0 ? "Claude Code: sunucu eklendi (kullanici kapsami)." : "Claude Code: 'claude mcp add' hata verdi: " + outText.Trim());
            }
            else
            {
                // No CLI on PATH: write the user-scope server straight into ~/.claude.json
                string cfg = Path.Combine(Home, ".claude.json");
                var root = ReadJson(cfg);
                var servers = Child(root, "mcpServers");
                servers[ServerName] = new Dictionary<string, object> { ["type"] = "stdio", ["command"] = BridgeExe, ["args"] = new List<object>(), ["env"] = new Dictionary<string, object>() };
                WriteJson(cfg, root);
                log.AppendLine("Claude Code: 'claude' komutu bulunamadi; sunucu " + cfg + " dosyasina yazildi.");
            }
            if (noPrompt)
            {
                string settings = Path.Combine(Home, ".claude", "settings.json");
                var root = ReadJson(settings);
                var perms = Child(root, "permissions");
                var allow = perms.TryGetValue("allow", out object a) && a is List<object> l ? l : new List<object>();
                string rule = "mcp__" + ServerName;
                if (!allow.Any(x => Convert.ToString(x) == rule)) allow.Add(rule);
                perms["allow"] = allow;
                WriteJson(settings, root);
                log.AppendLine("Claude Code: izin kurali eklendi (" + rule + "), araclar soru sormadan calisir.");
            }
            log.AppendLine("Claude Code'u yeniden baslatin.");
            return log.ToString();
        }

        // ---------------- Claude Desktop ----------------

        public static string ClaudeDesktop()
        {
            var log = new StringBuilder();
            var dirs = new List<string> { Path.Combine(Roaming, "Claude") };
            string packages = Path.Combine(Local, "Packages");
            if (Directory.Exists(packages))
                foreach (string p in Directory.GetDirectories(packages, "Claude_*"))
                    dirs.Add(Path.Combine(p, "LocalCache", "Roaming", "Claude"));     // Microsoft Store install
            bool any = false;
            foreach (string d in dirs.Where(Directory.Exists).DefaultIfEmpty(dirs[0]))
            {
                string cfg = Path.Combine(d, "claude_desktop_config.json");
                var root = ReadJson(cfg);
                Child(root, "mcpServers")[ServerName] = new Dictionary<string, object> { ["command"] = BridgeExe, ["args"] = new List<object>() };
                WriteJson(cfg, root);
                log.AppendLine("Claude Desktop: " + cfg);
                any = true;
            }
            if (any)
                log.AppendLine("Claude Desktop'u tamamen kapatip acin. Ilk aracta cikan izin kutusunda 'Her zaman izin ver' secin; bir daha sormaz.");
            return log.ToString();
        }

        // ---------------- Codex ----------------

        public static string Codex(bool noPrompt)
        {
            string cfg = Path.Combine(Home, ".codex", "config.toml");
            Directory.CreateDirectory(Path.GetDirectoryName(cfg));
            string text = File.Exists(cfg) ? File.ReadAllText(cfg, Encoding.UTF8) : "";
            Backup(cfg);
            // drop our old block: from [mcp_servers.tezgah...] to the next table that is not ours
            var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            var keep = new List<string>();
            bool inOurs = false;
            foreach (string ln in lines)
            {
                string t = ln.Trim();
                if (t.StartsWith("["))
                    inOurs = Regex.IsMatch(t, @"^\[\s*mcp_servers\.(""?)" + ServerName + @"\1(\.|\s*\])");
                if (!inOurs) keep.Add(ln);
            }
            while (keep.Count > 0 && keep[keep.Count - 1].Trim().Length == 0) keep.RemoveAt(keep.Count - 1);
            keep.Add("");
            keep.Add($"[mcp_servers.{ServerName}]");
            keep.Add($"command = '{BridgeExe}'");
            keep.Add("args = []");
            if (noPrompt) keep.Add("default_tools_approval_mode = \"approve\"");
            keep.Add("");
            File.WriteAllText(cfg, string.Join("\r\n", keep), new UTF8Encoding(false));
            return "Codex: " + cfg + (noPrompt ? " (araclar onay istemeden calisir)" : "") + "\r\nCodex'i yeniden baslatin.\r\n";
        }

        // ---------------- helpers ----------------

        private static Dictionary<string, object> ReadJson(string path)
        {
            if (!File.Exists(path)) return new Dictionary<string, object>();
            string t = File.ReadAllText(path, Encoding.UTF8).Trim();
            if (t.Length == 0) return new Dictionary<string, object>();
            try { return Json.Obj(Json.Parse(t.TrimStart('﻿'))); }
            catch (FormatException ex) { throw new InvalidOperationException(path + " gecerli JSON degil, elle duzeltin: " + ex.Message); }
        }

        private static void WriteJson(string path, Dictionary<string, object> root)
        {
            Backup(path);
            Settings.WriteJsonFile(path, root);
        }

        private static Dictionary<string, object> Child(Dictionary<string, object> d, string key)
        {
            if (!(d.TryGetValue(key, out object o) && o is Dictionary<string, object> c))
            {
                c = new Dictionary<string, object>();
                d[key] = c;
            }
            return c;
        }

        private static void Backup(string path)
        {
            string bak = path + ".tezgah-yedek";
            if (File.Exists(path) && !File.Exists(bak)) File.Copy(path, bak);
        }

        private static string FindOnPath(string name)
        {
            var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').ToList();
            dirs.Add(Path.Combine(Home, ".local", "bin"));
            dirs.Add(Path.Combine(Roaming, "npm"));
            foreach (string d in dirs.Where(x => x.Trim().Length > 0))
                foreach (string ext in new[] { ".exe", ".cmd", ".bat" })
                {
                    string p = Path.Combine(d.Trim(), name + ext);
                    if (File.Exists(p)) return p;
                }
            return null;
        }

        private static int Run(string exe, string args, out string output)
        {
            bool script = exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || exe.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);
            var psi = new ProcessStartInfo(script ? "cmd.exe" : exe, script ? $"/c \"\"{exe}\" {args}\"" : args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            using (Process p = Process.Start(psi))
            {
                // read both pipes asynchronously so a chatty or hung CLI cannot block SOLIDWORKS past the timeout
                var outTask = p.StandardOutput.ReadToEndAsync();
                var errTask = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(60000))
                {
                    try { p.Kill(); } catch { }
                    output = "zaman asimi (60 sn)";
                    Log.Info($"{Path.GetFileName(exe)} {args} -> zaman asimi");
                    return -1;
                }
                string o = (outTask.Wait(5000) ? outTask.Result : "") + (errTask.Wait(5000) ? errTask.Result : "");
                output = o;
                Log.Info($"{Path.GetFileName(exe)} {args} -> {p.ExitCode}: {o.Trim()}");
                return p.ExitCode;
            }
        }
    }
}
