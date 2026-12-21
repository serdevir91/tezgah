using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using SolidWorks.Interop.swconst;

namespace Tezgah
{
    /// <summary>Writes Tezgah_selftest.txt to the desktop: versions, interop mode, event counters, macro folder.</summary>
    internal static class SelfTest
    {
        public static void Run(AddIn addIn)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{AddIn.Title} self-test {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Add-in version : {AddIn.Version}");
            sb.AppendLine($"Interop        : {AddIn.InteropMode}");
            sb.AppendLine($"SOLIDWORKS     : {addIn.SafeRevision()}");
            sb.AppendLine($".NET CLR       : {Environment.Version}");
            sb.AppendLine($"64-bit process : {Environment.Is64BitProcess}");
            sb.AppendLine($"Add-in path    : {Assembly.GetExecutingAssembly().Location}");
            sb.AppendLine($"Log file       : {Log.FilePath}");

            string dir = MacroRunner.MacroDir();
            sb.AppendLine($"Macro folder   : {dir ?? "(not found)"}");
            sb.AppendLine($"Settings       : {Settings.FilePath}");
            foreach (MacroDef m in Catalog.Load())
            {
                bool ok = m.FullPath != null && File.Exists(m.FullPath);
                sb.AppendLine($"  {(ok ? "ok     " : "MISSING")} {m.Key}{(m.User ? " (user)" : "")}{(m.Automatic ? $" [{m.Params.Count} settings]" : "")}");
            }

            sb.AppendLine("RunMacro2 module name probe (Merhaba.swb):");
            ProbeModules(addIn, sb);

            sb.AppendLine($"AI connection  : {AiServer.Status()}");

            sb.AppendLine("Event counters (Ctrl+S and document events are counted here):");
            lock (addIn.EventCounts)
            {
                if (addIn.EventCounts.Count == 0) sb.AppendLine("  (no events yet)");
                foreach (var kv in addIn.EventCounts.OrderBy(k => k.Key)) sb.AppendLine($"  {kv.Key} = {kv.Value}");
            }

            string text = sb.ToString();
            Log.Info("Self-test:\n" + text);
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string file = Path.Combine(desk, "Tezgah_selftest.txt");
            try { File.WriteAllText(file, text, Encoding.UTF8); } catch (Exception ex) { Log.Error("Could not write the report", ex); file = Log.FilePath; }
            addIn.Msg(text + "\nReport: " + file, swMessageBoxIcon_e.swMbInformation);
        }

        /// <summary>Runs Merhaba.swb with every module-name pattern; the first one that writes its file is remembered for all macros.</summary>
        internal static string ProbeModules(AddIn addIn, StringBuilder sb)
        {
            sb = sb ?? new StringBuilder();
            string swb = Path.Combine(MacroRunner.AddInDir, "Merhaba.swb");
            if (!File.Exists(swb)) { sb.AppendLine("  Merhaba.swb missing: " + swb); return null; }
            string flag = Path.Combine(Path.GetTempPath(), "Tezgah_merhaba.txt");
            string winner = null;
            foreach (string p in new[] { "{0}1", "", "{0}", "Module1" })
            {
                string module = string.Format(p, "Merhaba");
                try { File.Delete(flag); } catch { }
                bool ok = false;
                int err = -1;
                try { ok = addIn.App.RunMacro2(swb, module, "main", (int)swRunMacroOption_e.swRunMacroUnloadAfterRun, out err); }
                catch (Exception ex) { Log.Error("RunMacro2 exception", ex); }
                bool wrote = File.Exists(flag);
                sb.AppendLine($"  module='{module}' ok={ok} err={err} file={(wrote ? "written" : "none")}");
                if (ok && wrote && winner == null) winner = p;
            }
            if (winner != null)
            {
                MacroRunner.RegSet("ModulePattern", winner);
                sb.AppendLine($"  -> pattern '{winner}' saved (all macros try it first)");
            }
            else sb.AppendLine("  -> no working module name found");
            Log.Info("Module probe:\n" + sb);
            return winner;
        }
    }
}
