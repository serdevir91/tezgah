using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Tezgah.Shared;

namespace Tezgah
{
    internal sealed class ParamDef
    {
        public string Key, Label, Type, From, Default, Help;
        public bool Required;        // empty value blocks a ribbon run (settings page opens)
        public List<KeyValuePair<string, string>> Choices = new List<KeyValuePair<string, string>>();
    }

    /// <summary>One macro: built-in (macros\catalog.json) or added by the user (Settings > Add macros).</summary>
    internal sealed class MacroDef
    {
        public string File;          // built-in: file name in the macro folder; user: full path
        public string Title, Description, Group;
        public string Module = "", Proc = "main";
        public bool User;
        public List<ParamDef> Params = new List<ParamDef>();

        public string Key => User ? File : Path.GetFileName(File);     // settings key
        public string Stem => Path.GetFileNameWithoutExtension(File);
        public string FullPath => User ? File : MacroRunner.Find(File);
        public bool Automatic => Params.Count > 0;                          // speaks the job-file protocol (auto.vba)
    }

    internal static class Catalog
    {
        public const string UserGroup = "My macros";
        public const string OtherGroup = "Macros";

        // Ribbon group order; catalog.json gives each macro its "group".
        public static readonly string[] BuiltInGroupOrder = { "Properties", "Sheet / Profile", "Drawings", "Export", "Assembly", "Design tools", OtherGroup };

        public static string UserFile => Path.Combine(Settings.Dir, "kullanici_makrolari.json");

        public static List<MacroDef> Load()
        {
            var all = new List<MacroDef>();
            try { all.AddRange(LoadBuiltIn()); }
            catch (Exception ex) { Log.Error("catalog.json could not be read", ex); }
            try { all.AddRange(LoadUser()); }
            catch (Exception ex) { Log.Error("User macros could not be read", ex); }
            return all;
        }

        private static IEnumerable<MacroDef> LoadBuiltIn()
        {
            string dir = MacroRunner.MacroDir();
            string p = dir == null ? null : Path.Combine(dir, "catalog.json");
            if (p == null || !System.IO.File.Exists(p)) { Log.Error("catalog.json missing: " + (p ?? "(no macro folder)")); yield break; }
            var root = Json.Obj(Json.Parse(System.IO.File.ReadAllText(p, Encoding.UTF8)));
            if (!(root.TryGetValue("macros", out object list) && list is List<object> items)) yield break;
            foreach (object o in items)
            {
                var m = Json.Obj(o);
                string file = Json.Str(m, "file", "");
                if (file.Length == 0) continue;
                var def = new MacroDef
                {
                    File = file,
                    Title = Json.Str(m, "title", Path.GetFileNameWithoutExtension(file)),
                    Description = Json.Str(m, "description", ""),
                    Group = string.IsNullOrWhiteSpace(Json.Str(m, "group", "")) ? OtherGroup : Json.Str(m, "group", ""),
                };
                if (m.TryGetValue("params", out object ps) && ps is List<object> plist)
                    foreach (object po in plist) def.Params.Add(ReadParam(Json.Obj(po)));
                yield return def;
            }
        }

        private static ParamDef ReadParam(Dictionary<string, object> p)
        {
            var d = new ParamDef
            {
                Key = Json.Str(p, "key", ""), Label = Json.Str(p, "label", ""), Type = Json.Str(p, "type", "text"),
                From = Json.Str(p, "from", ""), Default = Json.Str(p, "default", ""), Help = Json.Str(p, "help", ""),
                Required = p.TryGetValue("required", out object rq) && (rq is bool rb ? rb : string.Equals(Convert.ToString(rq), "true", StringComparison.OrdinalIgnoreCase)),
            };
            if (p.TryGetValue("choices", out object cs) && cs is List<object> cl)
                foreach (object c in cl)
                    if (c is List<object> pair && pair.Count >= 2)
                        d.Choices.Add(new KeyValuePair<string, string>(Convert.ToString(pair[0]), Convert.ToString(pair[1])));
            if (d.Label.Length == 0) d.Label = d.Key;
            return d;
        }

        public static List<MacroDef> LoadUser()
        {
            var l = new List<MacroDef>();
            if (!System.IO.File.Exists(UserFile)) return l;
            var root = Json.Obj(Json.Parse(System.IO.File.ReadAllText(UserFile, Encoding.UTF8)));
            if (!(root.TryGetValue("macros", out object list) && list is List<object> items)) return l;
            foreach (object o in items)
            {
                var m = Json.Obj(o);
                string file = Json.Str(m, "file", "");
                if (file.Length == 0) continue;
                l.Add(new MacroDef
                {
                    File = file, User = true,
                    Title = Json.Str(m, "title", Path.GetFileNameWithoutExtension(file)),
                    Description = Json.Str(m, "description", ""),
                    Group = string.IsNullOrWhiteSpace(Json.Str(m, "group", "")) ? UserGroup : Json.Str(m, "group", ""),
                    Module = Json.Str(m, "module", ""),
                    Proc = string.IsNullOrWhiteSpace(Json.Str(m, "proc", "")) ? "main" : Json.Str(m, "proc", ""),
                });
            }
            return l;
        }

        public static void SaveUser(List<MacroDef> user)
        {
            var items = user.Select(m => (object)new Dictionary<string, object>
            {
                ["file"] = m.File, ["title"] = m.Title, ["group"] = m.Group, ["description"] = m.Description,
                ["module"] = m.Module, ["proc"] = m.Proc,
            }).ToList();
            Settings.WriteJsonFile(UserFile, new Dictionary<string, object> { ["macros"] = items });
        }
    }
}
