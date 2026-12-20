using System;
using System.Collections.Generic;
using System.IO;

namespace Tezgah.Shared
{
    /// <summary>
    /// MCP server over stdio (newline-delimited JSON-RPC 2.0). Tool calls are forwarded through <see cref="CallTool"/>,
    /// which the bridge wires to <see cref="AiWire.Call"/> and the tests wire to a fake.
    /// </summary>
    public sealed class McpServer
    {
        public const string ServerName = "tezgah";
        public const string DefaultProtocol = "2025-06-18";

        public Func<string, Dictionary<string, object>, int, Dictionary<string, object>> CallTool = AiWire.Call;
        public string Version = "0.0.0";

        public void Run(TextReader input, TextWriter output)
        {
            string line;
            while ((line = input.ReadLine()) != null)
            {
                if (line.Trim().Length == 0) continue;
                string reply = Handle(line);
                if (reply == null) continue;
                output.Write(reply + "\n");
                output.Flush();
            }
        }

        /// <summary>One JSON-RPC message in, one reply line out (null for notifications).</summary>
        public string Handle(string line)
        {
            Dictionary<string, object> msg;
            try { msg = Json.Obj(Json.Parse(line)); }
            catch (Exception ex) { return Error(null, -32700, "Parse error: " + ex.Message); }

            msg.TryGetValue("id", out object id);
            string method = Json.Str(msg, "method", "");
            bool isNotification = !msg.ContainsKey("id");
            var prm = Json.Obj(msg.TryGetValue("params", out object p) ? p : null);
            try
            {
                switch (method)
                {
                    case "initialize":
                        return Result(id, new Dictionary<string, object>
                        {
                            ["protocolVersion"] = Json.Str(prm, "protocolVersion", DefaultProtocol),
                            ["capabilities"] = new Dictionary<string, object> { ["tools"] = new Dictionary<string, object>() },
                            ["serverInfo"] = new Dictionary<string, object> { ["name"] = ServerName, ["version"] = Version },
                            ["instructions"] = "Controls the SOLIDWORKS session on this PC through the TEZGAH add-in. Start with sw_status. " +
                                               "Tools that change models or files (set_custom_property, save_document, export_document, run_macro, run_vba) act on the user's real files: " +
                                               "say what you will change before calling them. Lengths are mm, mass kg unless a tool says otherwise.",
                        });
                    case "ping":
                        return isNotification ? null : Result(id, new Dictionary<string, object>());
                    case "tools/list":
                        var tools = new List<object>();
                        foreach (AiTools.Def d in AiTools.All)
                            tools.Add(new Dictionary<string, object> { ["name"] = d.Name, ["description"] = d.Description, ["inputSchema"] = d.Schema });
                        return Result(id, new Dictionary<string, object> { ["tools"] = tools });
                    case "tools/call":
                        return Result(id, CallToolResult(prm));
                    default:
                        if (isNotification) return null;            // notifications/initialized, cancelled, ...
                        return Error(id, -32601, "Method not found: " + method);
                }
            }
            catch (Exception ex)
            {
                return isNotification ? null : Error(id, -32603, ex.Message);
            }
        }

        private Dictionary<string, object> CallToolResult(Dictionary<string, object> prm)
        {
            string name = Json.Str(prm, "name", "");
            var args = Json.Obj(prm.TryGetValue("arguments", out object a) ? a : null);
            AiTools.Def def = AiTools.Find(name);
            if (def == null) return ToolText("Unknown tool: " + name, true);
            int timeoutMs = (int)Math.Max(5, Math.Min(3600, Json.Num(args, "timeout_s", 120))) * 1000 + 5000;
            Dictionary<string, object> r = CallTool(name, args, timeoutMs);
            bool ok = Json.Bool(r, "ok", false);
            if (!ok) return ToolText(Json.Str(r, "error", "Bilinmeyen hata"), true);
            r.TryGetValue("result", out object res);
            return ToolText(res is string s ? s : Json.Write(res), false);
        }

        private static Dictionary<string, object> ToolText(string text, bool isError) => new Dictionary<string, object>
        {
            ["content"] = new List<object> { new Dictionary<string, object> { ["type"] = "text", ["text"] = text } },
            ["isError"] = isError,
        };

        private static string Result(object id, object result) =>
            Json.Write(new Dictionary<string, object> { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result });

        private static string Error(object id, int code, string message) =>
            Json.Write(new Dictionary<string, object>
            {
                ["jsonrpc"] = "2.0", ["id"] = id,
                ["error"] = new Dictionary<string, object> { ["code"] = code, ["message"] = message },
            });
    }
}
