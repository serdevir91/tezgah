using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Tezgah.Shared;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Tezgah
{
    /// <summary>AI tool implementations. Always called on the SOLIDWORKS main thread by AiServer.</summary>
    internal static class AiHandlers
    {
        internal sealed class ToolError : Exception
        {
            public ToolError(string m) : base(m) { }
        }

        public static object Run(AddIn addIn, string tool, Dictionary<string, object> a)
        {
            SldWorks app = addIn.App;
            switch (tool)
            {
                case "sw_status": return Status(addIn);
                case "list_open_documents": return OpenDocs(app);
                case "get_document_info": return DocInfo(Resolve(app, a));
                case "get_assembly_tree": return Tree(Resolve(app, a), a);
                case "get_selection": return Selection(Resolve(app, a));
                case "list_macros": return Macros(addIn);
                case "open_document": return Open(app, a);
                case "set_custom_property": return SetProp(Resolve(app, a), a);
                case "save_document": return Save(Resolve(app, a));
                case "export_document": return Export(Resolve(app, a), a);
                case "run_macro": return RunMacro(addIn, a);
                case "run_vba": return RunVba(addIn, a);
                default: throw new ToolError("Tool not implemented: " + tool);
            }
        }

        // ---------------- helpers ----------------

        private static string TypeName(int t) =>
            t == (int)swDocumentTypes_e.swDocPART ? "part" :
            t == (int)swDocumentTypes_e.swDocASSEMBLY ? "assembly" :
            t == (int)swDocumentTypes_e.swDocDRAWING ? "drawing" : "other";

        private static IEnumerable<ModelDoc2> Docs(SldWorks app)
        {
            var d = (ModelDoc2)app.GetFirstDocument();
            while (d != null)
            {
                yield return d;
                d = (ModelDoc2)d.GetNext();
            }
        }

        private static ModelDoc2 Resolve(SldWorks app, Dictionary<string, object> a)
        {
            string path = Json.Str(a, "path", "");
            if (string.IsNullOrWhiteSpace(path))
            {
                var active = (ModelDoc2)app.ActiveDoc;
                if (active == null) throw new ToolError("No open (active) document. Open a file with open_document.");
                return active;
            }
            foreach (ModelDoc2 d in Docs(app))
                if (string.Equals(d.GetPathName(), path, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(d.GetTitle(), path, StringComparison.OrdinalIgnoreCase))
                    return d;
            throw new ToolError("This document is not open: " + path + ". Use open_document first.");
        }

        private static Dictionary<string, object> Brief(ModelDoc2 d) => new Dictionary<string, object>
        {
            ["title"] = d.GetTitle(),
            ["path"] = d.GetPathName(),
            ["type"] = TypeName(d.GetType()),
        };

        private static double R(double v, int digits = 4) => Math.Round(v, digits);

        // ---------------- read tools ----------------

        private static object Status(AddIn addIn)
        {
            SldWorks app = addIn.App;
            var active = (ModelDoc2)app.ActiveDoc;
            return new Dictionary<string, object>
            {
                ["solidworks_revision"] = addIn.SafeRevision(),
                ["addin"] = AddIn.Title + " " + AddIn.Version,
                ["interop"] = AddIn.InteropMode,
                ["active_document"] = active == null ? null : Brief(active),
                ["open_documents"] = Docs(app).Count(),
                ["macro_folder"] = MacroRunner.MacroDir(),
                ["units_note"] = "Tools return mm, kg, m3, m2.",
            };
        }

        private static object OpenDocs(SldWorks app)
        {
            var l = new List<object>();
            foreach (ModelDoc2 d in Docs(app))
            {
                Dictionary<string, object> b = Brief(d);
                b["unsaved_changes"] = d.GetSaveFlag();
                b["visible"] = d.Visible;
                l.Add(b);
            }
            return l;
        }

        private static Dictionary<string, object> Props(CustomPropertyManager cpm)
        {
            var d = new Dictionary<string, object>();
            if (cpm == null) return d;
            object namesObj = cpm.GetNames();
            if (!(namesObj is object[] names)) return d;
            foreach (object n in names)
            {
                string name = Convert.ToString(n);
                cpm.Get4(name, false, out string val, out string resolved);
                d[name] = val == resolved ? (object)val : new Dictionary<string, object> { ["value"] = val, ["resolved"] = resolved };
            }
            return d;
        }

        private static object DocInfo(ModelDoc2 d)
        {
            Dictionary<string, object> r = Brief(d);
            int type = d.GetType();
            r["unsaved_changes"] = d.GetSaveFlag();
            r["read_only"] = d.IsOpenedReadOnly();
            if (d.GetConfigurationNames() is object[] cfgs) r["configurations"] = cfgs.Select(Convert.ToString).ToList();
            string activeCfg = d.ConfigurationManager?.ActiveConfiguration?.Name;
            r["active_configuration"] = activeCfg;
            r["file_properties"] = Props(d.Extension.CustomPropertyManager[""]);
            if (type != (int)swDocumentTypes_e.swDocDRAWING && activeCfg != null)
                r["configuration_properties"] = Props(d.Extension.CustomPropertyManager[activeCfg]);

            if (type == (int)swDocumentTypes_e.swDocPART)
            {
                string mat = ((PartDoc)d).GetMaterialPropertyName2(activeCfg ?? "", out string db);
                r["material"] = string.IsNullOrEmpty(mat) ? null : new Dictionary<string, object> { ["name"] = mat, ["database"] = db };
            }

            if (type != (int)swDocumentTypes_e.swDocDRAWING)
            {
                try
                {
                    var mp = (MassProperty)d.Extension.CreateMassProperty();
                    if (mp != null)
                    {
                        var com = mp.CenterOfMass as double[];
                        r["mass"] = new Dictionary<string, object>
                        {
                            ["mass_kg"] = R(mp.Mass, 6),
                            ["volume_m3"] = R(mp.Volume, 9),
                            ["surface_m2"] = R(mp.SurfaceArea, 6),
                            ["center_of_mass_mm"] = com == null ? null : com.Take(3).Select(v => R(v * 1000, 3)).ToList(),
                        };
                    }
                }
                catch (Exception ex) { r["mass_error"] = ex.Message; }

                double[] box = null;
                try
                {
                    box = type == (int)swDocumentTypes_e.swDocPART
                        ? ((PartDoc)d).GetPartBox(true) as double[]
                        : ((AssemblyDoc)d).GetBox((int)swBoundingBoxOptions_e.swBoundingBoxIncludeRefPlanes) as double[];
                }
                catch { }
                if (box != null && box.Length >= 6)
                    r["bounding_box_mm"] = new Dictionary<string, object>
                    {
                        ["min"] = box.Take(3).Select(v => R(v * 1000, 2)).ToList(),
                        ["max"] = box.Skip(3).Take(3).Select(v => R(v * 1000, 2)).ToList(),
                        ["size"] = Enumerable.Range(0, 3).Select(i => R((box[i + 3] - box[i]) * 1000, 2)).ToList(),
                    };
            }
            return r;
        }

        private static object Tree(ModelDoc2 d, Dictionary<string, object> a)
        {
            if (d.GetType() != (int)swDocumentTypes_e.swDocASSEMBLY) throw new ToolError("Document is not an assembly: " + d.GetTitle());
            int maxDepth = (int)Json.Num(a, "max_depth", 3);
            int maxNodes = (int)Json.Num(a, "max_nodes", 2000);
            bool incSup = Json.Bool(a, "include_suppressed", false);
            var root = (Component2)d.ConfigurationManager.ActiveConfiguration.GetRootComponent3(true);
            int nodes = 0;
            bool truncated = false;
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            List<object> Walk(Component2 parent, int depth)
            {
                var list = new List<object>();
                if (!(parent.GetChildren() is object[] kids)) return list;
                foreach (object o in kids)
                {
                    var c = (Component2)o;
                    bool sup = c.IsSuppressed();
                    if (sup && !incSup) continue;
                    if (nodes >= maxNodes) { truncated = true; break; }
                    nodes++;
                    string file = c.GetPathName();
                    string cfg = c.ReferencedConfiguration;
                    string key = file + "|" + cfg;
                    counts[key] = counts.TryGetValue(key, out int n) ? n + 1 : 1;
                    var node = new Dictionary<string, object>
                    {
                        ["name"] = c.Name2,
                        ["file"] = file,
                        ["configuration"] = cfg,
                        ["suppressed"] = sup,
                        ["hidden"] = c.Visible == (int)swComponentVisibilityState_e.swComponentHidden,
                        ["exclude_from_bom"] = c.ExcludeFromBOM,
                        ["virtual"] = c.IsVirtual,
                    };
                    if (depth < maxDepth)
                    {
                        List<object> ch = Walk(c, depth + 1);
                        if (ch.Count > 0) node["children"] = ch;
                    }
                    else if (c.GetChildren() is object[] more && more.Length > 0) node["children_not_expanded"] = more.Length;
                    list.Add(node);
                }
                return list;
            }

            List<object> top = Walk(root, 1);
            return new Dictionary<string, object>
            {
                ["assembly"] = Brief(d),
                ["configuration"] = d.ConfigurationManager.ActiveConfiguration.Name,
                ["components_listed"] = nodes,
                ["truncated"] = truncated,
                ["tree"] = top,
                ["instance_counts"] = counts.OrderByDescending(k => k.Value).Select(k =>
                {
                    int bar = k.Key.LastIndexOf('|');
                    return (object)new Dictionary<string, object>
                    {
                        ["file"] = k.Key.Substring(0, bar),
                        ["configuration"] = k.Key.Substring(bar + 1),
                        ["count"] = k.Value,
                    };
                }).ToList(),
                ["note"] = "instance_counts covers the listed levels only (max_depth).",
            };
        }

        private static object Selection(ModelDoc2 d)
        {
            var sm = (SelectionMgr)d.SelectionManager;
            int n = sm.GetSelectedObjectCount2(-1);
            var l = new List<object>();
            for (int i = 1; i <= n; i++)
            {
                int t = sm.GetSelectedObjectType3(i, -1);
                var comp = sm.GetSelectedObjectsComponent4(i, -1) as Component2;
                l.Add(new Dictionary<string, object>
                {
                    ["index"] = i,
                    ["type"] = Enum.IsDefined(typeof(swSelectType_e), t) ? ((swSelectType_e)t).ToString() : t.ToString(),
                    ["component"] = comp?.Name2,
                    ["component_file"] = comp?.GetPathName(),
                });
            }
            return new Dictionary<string, object> { ["document"] = Brief(d), ["count"] = n, ["items"] = l };
        }

        private static object Macros(AddIn addIn) =>
            Catalog.Load().Select(m =>
            {
                Dictionary<string, string> cur = MacroRunner.Values(addIn, m, null);
                return (object)new Dictionary<string, object>
                {
                    ["macro"] = m.Key,
                    ["title"] = m.Title,
                    ["group"] = m.Group,
                    ["description"] = m.Description,
                    ["user_added"] = m.User,
                    ["found"] = m.FullPath != null && File.Exists(m.FullPath),
                    ["runs_without_window"] = m.Automatic && !MacroRunner.UsesOwnWindow(m),
                    ["settings"] = m.Params.Select(p => (object)new Dictionary<string, object>
                    {
                        ["key"] = p.Key, ["label"] = p.Label, ["type"] = p.Type, ["help"] = p.Help,
                        ["value"] = cur.TryGetValue(p.Key, out string v) ? v : "",
                        ["choices"] = p.Choices.Select(c => (object)new Dictionary<string, object> { ["value"] = c.Key, ["label"] = c.Value }).ToList(),
                    }).ToList(),
                };
            }).ToList();

        // ---------------- write tools ----------------

        private static object Open(SldWorks app, Dictionary<string, object> a)
        {
            string path = Json.Str(a, "path", "");
            if (!File.Exists(path)) throw new ToolError("File not found: " + path);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            int type = ext == ".sldprt" ? (int)swDocumentTypes_e.swDocPART
                : ext == ".sldasm" ? (int)swDocumentTypes_e.swDocASSEMBLY
                : ext == ".slddrw" ? (int)swDocumentTypes_e.swDocDRAWING
                : throw new ToolError("Unsupported extension: " + ext);
            int opts = (int)swOpenDocOptions_e.swOpenDocOptions_Silent;
            if (Json.Bool(a, "read_only", true)) opts |= (int)swOpenDocOptions_e.swOpenDocOptions_ReadOnly;
            bool visible = Json.Bool(a, "visible", true);
            if (!visible) app.DocumentVisible(false, type);
            int err = 0, warn = 0;
            ModelDoc2 d;
            try { d = (ModelDoc2)app.OpenDoc6(path, type, opts, "", ref err, ref warn); }
            finally { if (!visible) app.DocumentVisible(true, type); }
            if (d == null) throw new ToolError($"Could not open: {path} (error {err}, warning {warn})");
            Dictionary<string, object> r = Brief(d);
            r["warnings"] = warn;
            r["read_only"] = d.IsOpenedReadOnly();
            return r;
        }

        private static object SetProp(ModelDoc2 d, Dictionary<string, object> a)
        {
            string name = Json.Str(a, "name", "");
            string value = Json.Str(a, "value", "");
            string cfg = Json.Str(a, "configuration", "") ?? "";
            if (name.Length == 0) throw new ToolError("name is empty");
            if (d.IsOpenedReadOnly()) throw new ToolError("Document is open read-only: " + d.GetTitle());
            CustomPropertyManager cpm = d.Extension.CustomPropertyManager[cfg];
            if (cpm == null) throw new ToolError("Configuration not found: " + cfg);
            int res = cpm.Add3(name, (int)swCustomInfoType_e.swCustomInfoText, value, (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
            cpm.Get4(name, false, out string val, out string resolved);
            return new Dictionary<string, object>
            {
                ["document"] = Brief(d), ["configuration"] = cfg, ["name"] = name, ["value"] = val, ["resolved"] = resolved,
                ["status"] = Enum.IsDefined(typeof(swCustomInfoAddResult_e), res) ? ((swCustomInfoAddResult_e)res).ToString() : res.ToString(),
                ["saved"] = false,
            };
        }

        private static object Save(ModelDoc2 d)
        {
            int err = 0, warn = 0;
            bool ok = d.Save3((int)swSaveAsOptions_e.swSaveAsOptions_Silent, ref err, ref warn);
            if (!ok) throw new ToolError($"Could not save: {d.GetTitle()} (error {err}, warning {warn})");
            return new Dictionary<string, object> { ["document"] = Brief(d), ["saved"] = true, ["warnings"] = warn };
        }

        private static object Export(ModelDoc2 d, Dictionary<string, object> a)
        {
            string outPath = Json.Str(a, "out_path", "");
            if (string.IsNullOrWhiteSpace(outPath) || Path.GetExtension(outPath).Length < 2) throw new ToolError("out_path must be a full path with an extension");
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            int err = 0, warn = 0;
            bool ok = d.Extension.SaveAs(outPath, (int)swSaveAsVersion_e.swSaveAsCurrentVersion,
                (int)(swSaveAsOptions_e.swSaveAsOptions_Silent | swSaveAsOptions_e.swSaveAsOptions_Copy), null, ref err, ref warn);
            if (!ok || !File.Exists(outPath)) throw new ToolError($"Could not export: {outPath} (error {err}, warning {warn}). For sheet-metal flat pattern DXF use the SacDWG macro.");
            return new Dictionary<string, object> { ["document"] = Brief(d), ["out_path"] = outPath, ["bytes"] = new FileInfo(outPath).Length, ["warnings"] = warn };
        }

        private static object RunMacro(AddIn addIn, Dictionary<string, object> a)
        {
            string name = Json.Str(a, "macro", "");
            MacroDef m = Catalog.Load().FirstOrDefault(x => string.Equals(x.Key, name, StringComparison.OrdinalIgnoreCase)
                                                         || string.Equals(x.Stem, Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase));
            if (m == null) throw new ToolError("Unknown macro: " + name + ". See list_macros.");
            if (m.FullPath == null || !File.Exists(m.FullPath)) throw new ToolError("Macro file not found: " + m.File);
            var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (a.TryGetValue("settings", out object so) && so is Dictionary<string, object> sd)
                foreach (var kv in sd) overrides[kv.Key] = kv.Value is bool b ? (b ? "1" : "0") : Convert.ToString(kv.Value, System.Globalization.CultureInfo.InvariantCulture);
            MacroRunner.RunResult r = MacroRunner.Run(addIn, m, overrides);
            if (r.Error != 0) throw new ToolError($"Macro did not run: {m.Key} (RunMacro2 error {r.Error})");
            return new Dictionary<string, object>
            {
                ["macro"] = m.Key, ["automatic"] = r.Automatic, ["status"] = r.Automatic ? r.Status : "ran in its own window",
                ["messages"] = r.Messages, ["report"] = r.Report,
                ["settings_used"] = r.Automatic ? MacroRunner.Values(addIn, m, overrides) : null,
            };
        }

        private static object RunVba(AddIn addIn, Dictionary<string, object> a)
        {
            string code = Json.Str(a, "code", "");
            if (code.Trim().Length == 0) throw new ToolError("code is empty");
            string decl = Json.Str(a, "declarations", "");
            string dir = Path.Combine(Path.GetTempPath(), "Tezgah");
            Directory.CreateDirectory(dir);
            string stamp = DateTime.Now.ToString("HHmmssfff");
            string outPath = Path.Combine(dir, "ai_cikti_" + stamp + ".txt");
            string swb = Path.Combine(dir, "TezgahAI" + stamp + ".swb");
            File.WriteAllText(swb, VbaSource(code, decl, outPath), Encoding.Default);   // system ANSI code page, like a hand-written .swb
            int err = MacroRunner.RunSwb(addIn, swb, out string module);
            string output = File.Exists(outPath) ? File.ReadAllText(outPath, Encoding.Default) : "";
            try { File.Delete(swb); File.Delete(outPath); } catch { }
            if (err != 0)
                throw new ToolError($"VBA did not run (RunMacro2 error {err}). On a compile error SOLIDWORKS may have opened a VBA error window; the user has to close it. Output: {output}");
            return new Dictionary<string, object> { ["output"] = output.TrimEnd('\r', '\n'), ["module"] = module };
        }

        internal static string VbaSource(string code, string decl, string outPath)
        {
            var sb = new StringBuilder();
            sb.Append("' TEZGAH AI temporary macro - generated automatically\r\n");
            sb.Append("Dim swApp As Object\r\nDim TEZGAH_OUT As String\r\n\r\n");
            sb.Append("Sub Out(ByVal s As Variant)\r\n    Dim f As Integer\r\n    f = FreeFile\r\n    Open TEZGAH_OUT For Append As #f\r\n    Print #f, CStr(s)\r\n    Close #f\r\nEnd Sub\r\n\r\n");
            if (!string.IsNullOrWhiteSpace(decl)) sb.Append(Crlf(decl)).Append("\r\n\r\n");
            sb.Append("Sub main()\r\n    Set swApp = Application.SldWorks\r\n");
            sb.Append("    TEZGAH_OUT = \"").Append(outPath.Replace("\"", "\"\"")).Append("\"\r\n");
            sb.Append("    On Error GoTo TEZGAH_ERR\r\n");
            sb.Append(Crlf(code)).Append("\r\n");
            sb.Append("    Exit Sub\r\nTEZGAH_ERR:\r\n    Out \"ERROR \" & Err.Number & \": \" & Err.Description\r\nEnd Sub\r\n");
            return sb.ToString();
        }

        private static string Crlf(string s) => s.Replace("\r\n", "\n").Replace("\n", "\r\n");
    }
}
