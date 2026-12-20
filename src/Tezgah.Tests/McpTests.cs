using System.Collections.Generic;
using System.IO;
using Tezgah.Shared;
using Xunit;

namespace Tezgah.Tests
{
    public class JsonTests
    {
        [Fact]
        public void RoundTripKeepsTypesAndTurkishText()
        {
            string src = "{\"a\":1,\"b\":-2.5,\"c\":\"Ölçü \\\"İş\\\"\\n\",\"d\":[true,false,null],\"e\":{}}";
            var o = Json.Obj(Json.Parse(src));
            Assert.Equal(1.0, o["a"]);
            Assert.Equal(-2.5, o["b"]);
            Assert.Equal("Ölçü \"İş\"\n", o["c"]);
            Assert.Equal(3, ((List<object>)o["d"]).Count);
            Assert.Equal(src, Json.Write(o));
        }

        [Fact]
        public void UnicodeEscapeAndBadInput()
        {
            Assert.Equal("ş", Json.Parse("\"\\u015f\""));
            Assert.Throws<System.FormatException>(() => Json.Parse("{\"a\":}"));
            Assert.Throws<System.FormatException>(() => Json.Parse("[1,2"));
        }

        [Fact]
        public void NumbersUseInvariantCulture()
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            Assert.Equal("[1.25,3]", Json.Write(new List<object> { 1.25, 3.0 }));
            Assert.Equal(1.25, Json.Parse("1.25"));
        }
    }

    public class FileFormatTests
    {
        [Fact]
        public void PrettyJsonParsesBackToSameValue()
        {
            string src = "{\"a\":{\"b\":[1,\"x, {y}\",[]],\"c\":{}},\"d\":\"\\\"q\\\"\"}";
            object o = Json.Parse(src);
            string pretty = Json.WritePretty(o);
            Assert.Contains("\n", pretty);
            Assert.Equal(src, Json.Write(Json.Parse(pretty)));
        }

        [Fact]
        public void BundledCatalogIsReadable()
        {
            string dir = System.AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "macros", "catalog.json"))) dir = Path.GetDirectoryName(dir);
            Assert.NotNull(dir);
            var root = Json.Obj(Json.Parse(File.ReadAllText(Path.Combine(dir, "macros", "catalog.json"))));
            var macros = (List<object>)root["macros"];
            Assert.True(macros.Count >= 13);
            var known = new HashSet<string> { "folder", "asm", "template", "file", "bool", "choice", "text", "int", "material" };
            foreach (object mo in macros)
            {
                var m = Json.Obj(mo);
                Assert.True(File.Exists(Path.Combine(dir, "macros", (string)m["file"])), (string)m["file"]);
                if (!m.TryGetValue("params", out object ps)) continue;
                foreach (object po in (List<object>)ps)
                {
                    var p = Json.Obj(po);
                    Assert.Contains((string)p["type"], known);
                    if (p.TryGetValue("default", out object d)) Assert.IsType<string>(d);
                }
            }
        }
    }

    public class McpServerTests
    {
        private static Dictionary<string, object> Reply(McpServer s, string line) => Json.Obj(Json.Parse(s.Handle(line)));

        [Fact]
        public void InitializeEchoesProtocolAndListsTools()
        {
            var s = new McpServer { Version = "0.1.0" };
            var init = Json.Obj(Reply(s, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-03-26\"}}")["result"]);
            Assert.Equal("2025-03-26", init["protocolVersion"]);
            Assert.Null(s.Handle("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}"));

            var list = Json.Obj(Reply(s, "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}")["result"]);
            var tools = (List<object>)list["tools"];
            Assert.Equal(AiTools.All.Count, tools.Count);
            foreach (object t in tools)
            {
                var d = Json.Obj(t);
                Assert.False(string.IsNullOrEmpty((string)d["name"]));
                Assert.Equal("object", Json.Obj(d["inputSchema"])["type"]);
            }
        }

        [Fact]
        public void ToolCallForwardsArgumentsAndWrapsResult()
        {
            string seenTool = null;
            Dictionary<string, object> seenArgs = null;
            var s = new McpServer
            {
                CallTool = (tool, args, ms) =>
                {
                    seenTool = tool;
                    seenArgs = args;
                    return new Dictionary<string, object> { ["ok"] = true, ["result"] = new Dictionary<string, object> { ["docs"] = 2.0 } };
                },
            };
            var r = Json.Obj(Reply(s, "{\"jsonrpc\":\"2.0\",\"id\":\"x\",\"method\":\"tools/call\",\"params\":{\"name\":\"get_assembly_tree\",\"arguments\":{\"max_depth\":2}}}")["result"]);
            Assert.Equal("get_assembly_tree", seenTool);
            Assert.Equal(2.0, seenArgs["max_depth"]);
            Assert.Equal(false, r["isError"]);
            var text = (string)Json.Obj(((List<object>)r["content"])[0])["text"];
            Assert.Equal("{\"docs\":2}", text);
        }

        [Fact]
        public void ToolErrorsAndUnknownsAreReported()
        {
            var s = new McpServer { CallTool = (t, a, ms) => AiWire.Fail("SOLIDWORKS kapali") };
            var r = Json.Obj(Reply(s, "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"sw_status\"}}")["result"]);
            Assert.Equal(true, r["isError"]);
            var unknown = Json.Obj(Reply(s, "{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"nope\"}}")["result"]);
            Assert.Equal(true, unknown["isError"]);
            var err = Json.Obj(Reply(s, "{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"foo\"}")["error"]);
            Assert.Equal(-32601.0, err["code"]);
            Assert.Equal(-32700.0, Json.Obj(Reply(s, "not json")["error"])["code"]);
        }

        [Fact]
        public void RunLoopWritesOneLinePerRequest()
        {
            var s = new McpServer();
            var input = new StringReader("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n\n{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}\n");
            var output = new StringWriter();
            s.Run(input, output);
            Assert.Equal("{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{}}\n", output.ToString());
        }

        [Fact]
        public void BridgeReportsMissingAddin()
        {
            // No ai.json on this machine (or a dead port): the bridge must answer, not hang.
            var r = AiWire.Call("sw_status", null, 2000);
            Assert.Equal(false, r["ok"]);
        }
    }
}
