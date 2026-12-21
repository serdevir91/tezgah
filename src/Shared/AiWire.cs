using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Tezgah.Shared
{
    /// <summary>
    /// Add-in &lt;-&gt; bridge wire: TCP on 127.0.0.1 only, one JSON line per request and per reply.
    /// Request {"token","tool","args"}; reply {"ok":true,"result":...} or {"ok":false,"error":"..."}.
    /// The add-in writes port + random token to %LOCALAPPDATA%\Tezgah\ai.json on every start.
    /// </summary>
    public static class AiWire
    {
        public const int BasePort = 47800;
        public const int PortCount = 10;

        public static string InfoPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tezgah", "ai.json");

        public static Dictionary<string, object> ReadInfo()
        {
            string p = InfoPath;
            if (!File.Exists(p)) return null;
            return Json.Obj(Json.Parse(File.ReadAllText(p, Encoding.UTF8)));
        }

        /// <summary>Bridge side: send one request, wait for one reply line.</summary>
        public static Dictionary<string, object> Call(string tool, Dictionary<string, object> args, int timeoutMs)
        {
            Dictionary<string, object> info = ReadInfo();
            if (info == null)
                return Fail("The SOLIDWORKS add-in is not running (no ai.json). Open SOLIDWORKS and check that the TEZGAH add-in is loaded.");
            int port = (int)Json.Num(info, "port", 0);
            string token = Json.Str(info, "token", "");
            var req = new Dictionary<string, object> { ["token"] = token, ["tool"] = tool, ["args"] = args ?? new Dictionary<string, object>() };
            try
            {
                using (var c = new TcpClient())
                {
                    IAsyncResult ar = c.BeginConnect(IPAddress.Loopback, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(3000)) return Fail("Could not connect to the SOLIDWORKS add-in (port " + port + "). SOLIDWORKS may be closed.");
                    c.EndConnect(ar);
                    c.ReceiveTimeout = timeoutMs;
                    c.SendTimeout = 10000;
                    using (NetworkStream ns = c.GetStream())
                    {
                        byte[] data = new UTF8Encoding(false).GetBytes(Json.Write(req) + "\n");
                        ns.Write(data, 0, data.Length);
                        string line = ReadLine(ns);
                        if (line == null) return Fail("The add-in closed the connection without a reply.");
                        return Json.Obj(Json.Parse(line));
                    }
                }
            }
            catch (IOException) { return Fail("Timeout: SOLIDWORKS is busy or a window is waiting for an answer."); }
            catch (SocketException ex) { return Fail("Could not connect to the SOLIDWORKS add-in: " + ex.Message); }
        }

        /// <summary>Reads bytes up to '\n' and decodes UTF-8 (max 64 MB).</summary>
        public static string ReadLine(Stream s)
        {
            var buf = new MemoryStream();
            while (true)
            {
                int b = s.ReadByte();
                if (b < 0) return buf.Length == 0 ? null : Encoding.UTF8.GetString(buf.ToArray());
                if (b == '\n') return Encoding.UTF8.GetString(buf.ToArray()).TrimEnd('\r');
                buf.WriteByte((byte)b);
                if (buf.Length > 64L * 1024 * 1024) throw new IOException("Line too long");
            }
        }

        public static Dictionary<string, object> Fail(string msg) => new Dictionary<string, object> { ["ok"] = false, ["error"] = msg };
    }
}
