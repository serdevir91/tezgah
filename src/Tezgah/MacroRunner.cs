using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.Win32;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Tezgah
{
    /// <summary>
    /// Runs macros. Built-in macros run in automatic mode: TEZGAH writes the job file that auto.vba reads
    /// (%TEMP%\MontajEditor_is.txt, UTF-16, KEY=value), so the macro opens no window and takes its values from the
    /// central settings. Its messages come back through the RESULT file.
    /// </summary>
    internal static class MacroRunner
    {
        internal const string RegKey = @"Software\Tezgah";
        internal const string JobFileName = "MontajEditor_is.txt";   // contract with macros\src\auto.vba

        // Module-name patterns for a text macro; "{0}" = file name without extension.
        // The one that worked last (found by Oz-test with Merhaba.swb) is tried first.
        private static readonly string[] Patterns = { "{0}1", "", "{0}", "Module1" };

        internal sealed class RunResult
        {
            public int Error;                      // 0 = RunMacro2 succeeded
            public string Status = "";             // from the RESULT file: started, ok, cancelled, error...
            public List<string> Messages = new List<string>();
            public string Report = "";
            public bool Automatic;
        }

        // ---------------- macro folder ----------------

        /// <summary>Macro folder: Ayarlar choice, else the first parent folder holding macros\catalog.json.</summary>
        public static string MacroDir()
        {
            string d = Settings.General("macro_dir", "");
            if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) return d;
            for (string dir = AddInDir; dir != null; dir = Path.GetDirectoryName(dir))
            {
                string m = Path.Combine(dir, "macros");
                if (File.Exists(Path.Combine(m, "catalog.json"))) return m;
            }
            return null;
        }

        internal static string AddInDir => Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);

        internal static string Find(string macroFile)
        {
            string dir = MacroDir();
            string p = dir == null ? null : Path.Combine(dir, macroFile);
            return p != null && File.Exists(p) ? p : null;
        }

        // ---------------- run ----------------

        public static void RunFromRibbon(AddIn addIn, MacroDef m)
        {
            string path = m.FullPath;
            if (path == null || !File.Exists(path))
            {
                addIn.Msg($"Makro dosyası bulunamadı: {m.File}\nAyarlar > Genel > Makro klasörü ile klasörü seçin.", swMessageBoxIcon_e.swMbWarning);
                SettingsForm.Open(addIn, SettingsForm.GeneralPage);
                return;
            }
            List<string> missing = MissingValues(addIn, m);
            if (missing.Count > 0)
            {
                addIn.Msg($"{m.Title}: şu ayarlar boş:\n- {string.Join("\n- ", missing)}\n\nAyarlar penceresi açılıyor.", swMessageBoxIcon_e.swMbWarning);
                SettingsForm.Open(addIn, m.Key);
                return;
            }
            RunResult r = Run(addIn, m, null);
            ShowResult(addIn, m, r);
        }

        /// <summary>Runs one macro. Built-in macros get a job file with the saved settings plus <paramref name="overrides"/>.</summary>
        public static RunResult Run(AddIn addIn, MacroDef m, Dictionary<string, string> overrides)
        {
            var res = new RunResult();
            string path = m.FullPath ?? throw new FileNotFoundException("Makro dosyasi yok: " + m.File);
            bool auto = m.Automatic && !UsesOwnWindow(m);
            string resultPath = null;
            if (auto)
            {
                Dictionary<string, string> values = Values(addIn, m, overrides);
                if (values.TryGetValue("OPEN", out string open) && open.Length > 0) OpenAndActivate(addIn, open);
                resultPath = Path.Combine(Path.GetTempPath(), "Tezgah", "sonuc_" + m.Stem + ".txt");
                Directory.CreateDirectory(Path.GetDirectoryName(resultPath));
                try { File.Delete(resultPath); } catch { }
                WriteJob(m.Stem, values, resultPath);
                res.Automatic = true;
            }
            try
            {
                res.Error = RunSwb(addIn, path, out string module, m.Module, m.Proc);
            }
            finally
            {
                if (auto) try { File.Delete(JobPath); } catch { }   // never leave a job for a later manual run
            }
            if (resultPath != null)
            {
                if (File.Exists(resultPath)) ReadResult(resultPath, res);
                else if (res.Error == 0)
                {
                    // the macro ran but never wrote a result: it did not pick up the job (old .swb without auto.vba,
                    // expired job, or it quit before AppInit)
                    res.Status = "sonuc_yok";
                    res.Messages.Add("Makro otomatik moda girmedi (sonuç dosyası yazılmadı). Makro dosyası güncel mi? " +
                                     "Ayarlar > makro sayfasında \"Kendi penceresiyle çalıştır\" ile deneyin.");
                }
            }
            return res;
        }

        public static bool UsesOwnWindow(MacroDef m) =>
            Settings.GeneralBool("legacy_ui", false) || Settings.MacroValue(m.Key, "__own_window") == "1";

        /// <summary>Saved settings + defaults + active-document fallbacks (+ overrides), as the macro reads them.</summary>
        public static Dictionary<string, string> Values(AddIn addIn, MacroDef m, Dictionary<string, string> overrides)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (ParamDef p in m.Params)
            {
                string v = Settings.MacroValue(m.Key, p.Key) ?? p.Default ?? "";
                if (overrides != null && overrides.TryGetValue(p.Key, out string o)) v = o ?? "";
                if (v.Length == 0) v = FromActive(addIn, p);
                d[p.Key] = v.Replace("\r", " ").Replace("\n", " ");
            }
            if (overrides != null)
                foreach (var kv in overrides) if (!d.ContainsKey(kv.Key)) d[kv.Key] = kv.Value ?? "";
            return d;
        }

        /// <summary>Empty folder/assembly/template values come from the active document and the general template.</summary>
        private static string FromActive(AddIn addIn, ParamDef p)
        {
            try
            {
                var doc = (ModelDoc2)addIn.App.ActiveDoc;
                string path = doc?.GetPathName() ?? "";
                switch (p.From)
                {
                    case "folder": return path.Length > 0 ? Path.GetDirectoryName(path) : "";
                    case "asm": return doc != null && doc.GetType() == (int)swDocumentTypes_e.swDocASSEMBLY ? path : "";
                    case "template": return Settings.General("template", "");
                }
            }
            catch (Exception ex) { Log.Error("Etkin belgeden deger alinamadi", ex); }
            return "";
        }

        /// <summary>Folder/template values that are still empty after all fallbacks (the macro would stop on them).</summary>
        public static List<string> MissingValues(AddIn addIn, MacroDef m)
        {
            var miss = new List<string>();
            if (!m.Automatic || UsesOwnWindow(m)) return miss;
            Dictionary<string, string> v = Values(addIn, m, null);
            string scope = v.FirstOrDefault(kv => kv.Key.EndsWith("SCOPE", StringComparison.OrdinalIgnoreCase)).Value ?? "";
            foreach (ParamDef p in m.Params)
            {
                if (v[p.Key].Length > 0) continue;
                if (p.Type == "template" || p.Type == "material") miss.Add(p.Label);
                // a folder is needed unless the macro works on the active document / main assembly
                else if (p.Type == "folder" && p.From == "folder" && scope != "active") miss.Add(p.Label);
                // GorselAktar quits silently without an assembly path (OPEN/OPT.ASM have other fallbacks)
                else if (p.Type == "asm" && p.Key.Equals("ASM", StringComparison.OrdinalIgnoreCase) && scope != "active") miss.Add(p.Label);
            }
            return miss;
        }

        private static void OpenAndActivate(AddIn addIn, string path)
        {
            if (!File.Exists(path)) return;
            SldWorks app = addIn.App;
            var doc = app.GetOpenDocumentByName(path) as ModelDoc2;
            int err = 0, warn = 0;
            if (doc == null)
            {
                int type = path.EndsWith(".sldasm", StringComparison.OrdinalIgnoreCase) ? (int)swDocumentTypes_e.swDocASSEMBLY
                    : path.EndsWith(".slddrw", StringComparison.OrdinalIgnoreCase) ? (int)swDocumentTypes_e.swDocDRAWING
                    : (int)swDocumentTypes_e.swDocPART;
                doc = app.OpenDoc6(path, type, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref err, ref warn) as ModelDoc2;
                Log.Info($"Acildi (makro icin): {path} err={err} warn={warn}");
            }
            if (doc != null) app.ActivateDoc3(doc.GetTitle(), false, (int)swRebuildOnActivation_e.swDontRebuildActiveDoc, ref err);
        }

        // ---------------- job / result files (auto.vba contract) ----------------

        internal static string JobPath => Path.Combine(Path.GetTempPath(), JobFileName);

        private static void WriteJob(string macroName, Dictionary<string, string> values, string resultPath)
        {
            var sb = new StringBuilder();
            sb.Append("MACRO=").Append(macroName).Append("\r\n");
            sb.Append("EXPIRES=").Append(DateTime.Now.AddMinutes(3).ToString("yyyyMMddHHmmss")).Append("\r\n");
            sb.Append("RESULT=").Append(resultPath).Append("\r\n");
            foreach (var kv in values)
            {
                string k = kv.Key.ToUpperInvariant();
                if (k == "MACRO" || k == "EXPIRES" || k == "RESULT") continue;
                sb.Append(kv.Key).Append('=').Append(kv.Value).Append("\r\n");
            }
            File.WriteAllText(JobPath, sb.ToString(), Encoding.Unicode);   // UTF-16 LE with BOM, as OpenTextFile(-1) expects
            Log.Info("Is dosyasi yazildi: " + macroName + " (" + values.Count + " deger)");
        }

        private static void ReadResult(string path, RunResult r)
        {
            string text;
            byte[] raw = File.ReadAllBytes(path);
            if (raw.Length >= 2 && raw[0] == 0xFF && raw[1] == 0xFE) text = Encoding.Unicode.GetString(raw, 2, raw.Length - 2);
            else if (raw.Length > 1 && raw[1] == 0) text = Encoding.Unicode.GetString(raw);
            else text = Encoding.UTF8.GetString(raw);
            foreach (string line in text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                int k = line.IndexOf('=');
                if (k < 0) continue;
                string key = line.Substring(0, k), val = line.Substring(k + 1).Replace("\\n", "\n");
                if (key == "status") r.Status = val;
                else if (key == "msg") r.Messages.Add(val);
                else if (key == "report") r.Report = val;
            }
        }

        private static void ShowResult(AddIn addIn, MacroDef m, RunResult r)
        {
            if (r.Error != 0)
            {
                addIn.Msg($"Makro çalıştırılamadı: {m.Title}\nHata kodu {r.Error} ({(swRunMacroError_e)r.Error})\nAraçlar > Makro > Çalıştır ile elle çalıştırabilirsiniz.", swMessageBoxIcon_e.swMbStop);
                return;
            }
            if (!r.Automatic) return;   // the macro showed its own messages
            var sb = new StringBuilder();
            sb.Append(m.Title).Append(": ").Append(r.Status.Length == 0 ? "bitti" : r.Status).Append('\n');
            foreach (string msg in r.Messages) sb.Append('\n').Append(msg);
            if (r.Report.Length > 0) sb.Append("\n\nRapor: ").Append(r.Report);
            if (r.Status == "started")
                sb.Append("\n\nMakro sonucu yazmadan bitti. Ayrıntı için Kayıt dosyasına bakın.");
            addIn.Msg(sb.ToString(), r.Status == "error" ? swMessageBoxIcon_e.swMbStop : swMessageBoxIcon_e.swMbInformation);
        }

        // ---------------- RunMacro2 ----------------

        /// <summary>RunMacro2; tries module names until one is found. Returns 0 on success, else the last error code.</summary>
        internal static int RunSwb(AddIn addIn, string path, out string usedModule, string module = "", string proc = "main")
        {
            usedModule = null;
            string stem = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrWhiteSpace(proc)) proc = "main";
            // first run on this PC: find the module-name pattern with the harmless Merhaba probe before touching a real macro
            if (string.IsNullOrWhiteSpace(module) && RegGet("ModulePattern") == null)
                try { SelfTest.ProbeModules(addIn, null); } catch (Exception ex) { Log.Error("Modul sondasi", ex); }
            IEnumerable<string> names = string.IsNullOrWhiteSpace(module) ? Candidates(stem) : new[] { module };
            int last = -1;
            foreach (string mod in names)
            {
                bool ok = addIn.App.RunMacro2(path, mod, proc, (int)swRunMacroOption_e.swRunMacroUnloadAfterRun, out int err);
                Log.Info($"RunMacro2 {Path.GetFileName(path)} modul='{mod}' proc={proc} ok={ok} err={err}");
                if (ok)
                {
                    usedModule = mod;
                    if (string.IsNullOrWhiteSpace(module)) RememberPattern(stem, mod);
                    return 0;
                }
                last = err == 0 ? -1 : err;
                // these will not get better with another module name; anything else: try the next name
                if (err == (int)swRunMacroError_e.swRunMacroError_OpenFileFailed ||
                    err == (int)swRunMacroError_e.swRunMacroError_MacrosAreDisabled ||
                    err == (int)swRunMacroError_e.swRunMacroError_Busy) break;
            }
            return last;
        }

        internal static IEnumerable<string> Candidates(string stem)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string best = RegGet("ModulePattern");
            if (best != null && seen.Add(string.Format(best, stem))) yield return string.Format(best, stem);
            foreach (string p in Patterns)
            {
                string m = string.Format(p, stem);
                if (seen.Add(m)) yield return m;
            }
        }

        private static void RememberPattern(string stem, string module)
        {
            foreach (string p in Patterns)
                if (string.Equals(string.Format(p, stem), module, StringComparison.OrdinalIgnoreCase))
                {
                    RegSet("ModulePattern", p);
                    return;
                }
        }

        internal static string RegGet(string name)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegKey)) return k?.GetValue(name) as string;
            }
            catch { return null; }
        }

        internal static void RegSet(string name, string value)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegKey)) k.SetValue(name, value);
            }
            catch (Exception ex) { Log.Error("Kayit defteri yazilamadi", ex); }
        }
    }
}
