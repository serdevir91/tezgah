using System.Collections.Generic;

namespace Tezgah.Shared
{
    /// <summary>
    /// Tool list for AI clients (MCP). Shared as source by the add-in (executes them) and the MCP bridge (lists them
    /// even while SOLIDWORKS is closed). Keep names stable: AI client configs and prompts refer to them.
    /// </summary>
    public static class AiTools
    {
        public sealed class Def
        {
            public string Name;
            public string Description;
            public bool Writes;              // changes a model or files: logged, can be turned off in the add-in
            public Dictionary<string, object> Schema;
        }

        private static Dictionary<string, object> Prop(string type, string desc) =>
            new Dictionary<string, object> { ["type"] = type, ["description"] = desc };

        private static Dictionary<string, object> Schema(Dictionary<string, object> props, params string[] required)
        {
            var s = new Dictionary<string, object> { ["type"] = "object", ["properties"] = props ?? new Dictionary<string, object>() };
            if (required.Length > 0) s["required"] = new List<object>(required);
            return s;
        }

        private const string PathDesc = "Full path of an open document. Empty = the active document.";

        public static readonly List<Def> All = new List<Def>
        {
            new Def { Name = "sw_status", Description = "SOLIDWORKS version, add-in version, active document and number of open documents. Call this first.",
                Schema = Schema(null) },
            new Def { Name = "list_open_documents", Description = "All open documents: title, path, type (part/assembly/drawing), unsaved changes, visibility.",
                Schema = Schema(null) },
            new Def { Name = "get_document_info", Description = "Details of one open document: configurations, active configuration, file and configuration custom properties, material (part), mass properties (kg, m3, m2, center of mass) and bounding box (mm).",
                Schema = Schema(new Dictionary<string, object> { ["path"] = Prop("string", PathDesc) }) },
            new Def { Name = "get_assembly_tree", Description = "Component tree of an open assembly: name, file, referenced configuration, suppressed, hidden, excluded from BOM, virtual, children. Same file+configuration instances are counted.",
                Schema = Schema(new Dictionary<string, object> {
                    ["path"] = Prop("string", PathDesc),
                    ["max_depth"] = Prop("integer", "Levels to expand (default 3, top level = 1)."),
                    ["max_nodes"] = Prop("integer", "Stop after this many components (default 2000)."),
                    ["include_suppressed"] = Prop("boolean", "Include suppressed components (default false).") }) },
            new Def { Name = "get_selection", Description = "Objects currently selected in the active document: selection type and owning component.",
                Schema = Schema(null) },
            new Def { Name = "list_macros", Description = "Macros on the TEZGAH ribbon (built-in manufacturing macros and user-added ones) with their settings: key, type, choices and the value that would be used now.",
                Schema = Schema(null) },
            new Def { Name = "open_document", Writes = false, Description = "Open a SOLIDWORKS file (part, assembly, drawing). Read-only by default.",
                Schema = Schema(new Dictionary<string, object> {
                    ["path"] = Prop("string", "Full file path (.sldprt, .sldasm, .slddrw)."),
                    ["read_only"] = Prop("boolean", "Open read-only (default true)."),
                    ["visible"] = Prop("boolean", "Show the window (default true).") }, "path") },
            new Def { Name = "set_custom_property", Writes = true, Description = "Write one custom property (adds or overwrites). Does not save the file.",
                Schema = Schema(new Dictionary<string, object> {
                    ["path"] = Prop("string", PathDesc),
                    ["name"] = Prop("string", "Property name."),
                    ["value"] = Prop("string", "Value or expression, e.g. \"SW-Mass@Part1.SLDPRT\"."),
                    ["configuration"] = Prop("string", "Configuration name. Empty = file-level (Custom) properties.") }, "name", "value") },
            new Def { Name = "save_document", Writes = true, Description = "Save an open document (like Ctrl+S).",
                Schema = Schema(new Dictionary<string, object> { ["path"] = Prop("string", PathDesc) }) },
            new Def { Name = "export_document", Writes = true, Description = "Save a copy in another format; the format comes from the extension of out_path (.step .stp .x_t .igs .stl .pdf .dxf .dwg .png .jpg .eprt .easm). Does not change the original.",
                Schema = Schema(new Dictionary<string, object> {
                    ["path"] = Prop("string", PathDesc),
                    ["out_path"] = Prop("string", "Full output path with extension.") }, "out_path") },
            new Def { Name = "run_macro", Writes = true, Description = "Run a TEZGAH macro (see list_macros) with the user's saved settings, without opening a window. `settings` overrides single values for this run only (not saved). Returns the macro's status, messages and report path. Macros marked runs_without_window=false open their own window and wait for the user.",
                Schema = Schema(new Dictionary<string, object> {
                    ["macro"] = Prop("string", "Macro key from list_macros, e.g. TopluPDF.swb."),
                    ["settings"] = Prop("object", "Optional KEY -> value overrides, keys from list_macros settings (e.g. {\"OPT.DRYRUN\": \"1\"}).") }, "macro") },
            new Def { Name = "run_vba", Writes = true, Description =
                    "Run VBA code inside SOLIDWORKS and return its output. Full SOLIDWORKS API access: swApp (SldWorks) is set. " +
                    "Call Out \"text\" to return lines. `code` is the body of Sub main; put extra Sub/Function blocks in `declarations`. " +
                    "Late-bound (Dim x As Object). Errors are caught and returned. Use this for anything the other tools do not cover.",
                Schema = Schema(new Dictionary<string, object> {
                    ["code"] = Prop("string", "Statements for the body of Sub main."),
                    ["declarations"] = Prop("string", "Optional module-level code: Const, Dim, Sub, Function."),
                    ["timeout_s"] = Prop("integer", "Max seconds to wait for SOLIDWORKS (default 120).") }, "code") },
        };

        public static Def Find(string name) => All.Find(d => d.Name == name);
    }
}
