using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Tezgah.Shared;

namespace Tezgah
{
    /// <summary>
    /// All add-in settings in one file: %APPDATA%\Tezgah\ayarlar.json
    /// { "general": {...}, "macros": { "TopluPDF.swb": { "SCOPE": "folder", ... } } }.
    /// The central settings window edits it; ribbon buttons and the AI run_macro tool read it.
    /// </summary>
    internal static class Settings
    {
        public static string Dir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tezgah");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string FilePath => Path.Combine(Dir, "ayarlar.json");

        private static Dictionary<string, object> _root;

        private static Dictionary<string, object> Root
        {
            get
            {
                if (_root != null) return _root;
                try { _root = File.Exists(FilePath) ? Json.Obj(Json.Parse(File.ReadAllText(FilePath, Encoding.UTF8))) : null; }
                catch (Exception ex) { Log.Error("ayarlar.json okunamadi, varsayilanlar kullaniliyor", ex); }
                return _root ?? (_root = new Dictionary<string, object>());
            }
        }

        private static Dictionary<string, object> Section(string name)
        {
            if (!(Root.TryGetValue(name, out object o) && o is Dictionary<string, object> d))
            {
                d = new Dictionary<string, object>();
                Root[name] = d;
            }
            return d;
        }

        public static string General(string key, string def = "") => Json.Str(Section("general"), key, def);

        public static void SetGeneral(string key, string value) => Section("general")[key] = value;

        public static bool GeneralBool(string key, bool def) => General(key, def ? "1" : "0") == "1";

        /// <summary>Saved value of one macro parameter, or null when never set.</summary>
        public static string MacroValue(string macroKey, string paramKey)
        {
            var macros = Section("macros");
            return macros.TryGetValue(macroKey, out object o) ? Json.Str(o as Dictionary<string, object>, paramKey, null) : null;
        }

        public static void SetMacroValue(string macroKey, string paramKey, string value)
        {
            var macros = Section("macros");
            if (!(macros.TryGetValue(macroKey, out object o) && o is Dictionary<string, object> d))
            {
                d = new Dictionary<string, object>();
                macros[macroKey] = d;
            }
            d[paramKey] = value ?? "";
        }

        public static void Save() => WriteJsonFile(FilePath, Root);

        public static void Reload() => _root = null;

        /// <summary>Atomic write: temp file then replace, so a crash never leaves half a settings file.</summary>
        public static void WriteJsonFile(string path, object value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, Json.WritePretty(value), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
