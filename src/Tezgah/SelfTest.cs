using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using SolidWorks.Interop.swconst;

namespace Tezgah
{
    /// <summary>Writes Oz-test_rapor.txt to the desktop: versions, interop mode, event counters, macro folder.</summary>
    internal static class SelfTest
    {
        public static void Run(AddIn addIn)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{AddIn.Title} oz-test {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Eklenti surumu : {AddIn.Version}");
            sb.AppendLine($"Interop        : {AddIn.InteropMode}");
            sb.AppendLine($"SOLIDWORKS     : {addIn.SafeRevision()}");
            sb.AppendLine($".NET CLR       : {Environment.Version}");
            sb.AppendLine($"64 bit islem   : {Environment.Is64BitProcess}");
            sb.AppendLine($"Eklenti yolu   : {Assembly.GetExecutingAssembly().Location}");
            sb.AppendLine($"Kayit dosyasi  : {Log.FilePath}");

            string dir = MacroRunner.MacroDir();
            sb.AppendLine($"Makro klasoru  : {dir ?? "(bulunamadi)"}");
            sb.AppendLine($"Ayarlar        : {Settings.FilePath}");
            foreach (MacroDef m in Catalog.Load())
            {
                bool ok = m.FullPath != null && File.Exists(m.FullPath);
                sb.AppendLine($"  {(ok ? "var " : "YOK ")} {m.Key}{(m.User ? " (kullanici)" : "")}{(m.Automatic ? $" [{m.Params.Count} ayar]" : "")}");
            }

            sb.AppendLine("RunMacro2 modul adi denemesi (Merhaba.swb):");
            ProbeModules(addIn, sb);

            sb.AppendLine($"AI baglantisi  : {AiServer.Status()}");

            sb.AppendLine("Olay sayaclari (Ctrl+S ve belge olaylari burada sayilir):");
            lock (addIn.EventCounts)
            {
                if (addIn.EventCounts.Count == 0) sb.AppendLine("  (henuz olay yok)");
                foreach (var kv in addIn.EventCounts.OrderBy(k => k.Key)) sb.AppendLine($"  {kv.Key} = {kv.Value}");
            }

            string text = sb.ToString();
            Log.Info("Oz-test:\n" + text);
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string file = Path.Combine(desk, "Tezgah_oz-test.txt");
            try { File.WriteAllText(file, text, Encoding.UTF8); } catch (Exception ex) { Log.Error("Rapor yazilamadi", ex); file = Log.FilePath; }
            addIn.Msg(text + "\nRapor: " + file, swMessageBoxIcon_e.swMbInformation);
        }

        /// <summary>Runs Merhaba.swb with every module-name pattern; the first one that writes its file is remembered for all macros.</summary>
        internal static string ProbeModules(AddIn addIn, StringBuilder sb)
        {
            sb = sb ?? new StringBuilder();
            string swb = Path.Combine(MacroRunner.AddInDir, "Merhaba.swb");
            if (!File.Exists(swb)) { sb.AppendLine("  Merhaba.swb yok: " + swb); return null; }
            string flag = Path.Combine(Path.GetTempPath(), "Tezgah_merhaba.txt");
            string winner = null;
            foreach (string p in new[] { "{0}1", "", "{0}", "Module1" })
            {
                string module = string.Format(p, "Merhaba");
                try { File.Delete(flag); } catch { }
                bool ok = false;
                int err = -1;
                try { ok = addIn.App.RunMacro2(swb, module, "main", (int)swRunMacroOption_e.swRunMacroUnloadAfterRun, out err); }
                catch (Exception ex) { Log.Error("RunMacro2 istisnasi", ex); }
                bool wrote = File.Exists(flag);
                sb.AppendLine($"  modul='{module}' ok={ok} err={err} dosya={(wrote ? "yazildi" : "yok")}");
                if (ok && wrote && winner == null) winner = p;
            }
            if (winner != null)
            {
                MacroRunner.RegSet("ModulePattern", winner);
                sb.AppendLine($"  -> kalip '{winner}' kaydedildi (tum makrolar bunu once dener)");
            }
            else sb.AppendLine("  -> calisan modul adi bulunamadi");
            Log.Info("Modul sondasi:\n" + sb);
            return winner;
        }
    }
}
