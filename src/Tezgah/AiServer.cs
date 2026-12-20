using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Tezgah.Shared;

namespace Tezgah
{
    /// <summary>
    /// Local AI bridge endpoint inside SOLIDWORKS. Listens on 127.0.0.1 only, checks a random per-session token
    /// (written to ai.json, readable only by this Windows user), and runs every tool on the SOLIDWORKS UI thread.
    /// </summary>
    internal static class AiServer
    {
        private static TcpListener _listener;
        private static Thread _thread;
        private static Control _ui;            // created on the SW main thread; BeginInvoke marshals tool calls there
        private static string _token;
        private static int _port;
        private static volatile bool _running;

        public static bool Running => _running;

        public static bool EnabledSetting
        {
            get => MacroRunner.RegGet("AiEnabled") != "0";
            set => MacroRunner.RegSet("AiEnabled", value ? "1" : "0");
        }

        public static string Status() => _running ? $"acik, 127.0.0.1:{_port}" : "kapali";

        /// <summary>Call on the SOLIDWORKS main thread (ConnectToSW).</summary>
        public static void Start()
        {
            if (_running) return;
            if (_ui == null)
            {
                _ui = new Control();
                _ui.CreateControl();
                IntPtr unused = _ui.Handle;
            }
            for (int p = AiWire.BasePort; p < AiWire.BasePort + AiWire.PortCount; p++)
            {
                try
                {
                    var l = new TcpListener(IPAddress.Loopback, p);
                    l.Start();
                    _listener = l;
                    _port = p;
                    break;
                }
                catch (SocketException) { }
            }
            if (_listener == null) { Log.Error("AI: bos port bulunamadi"); return; }

            var rnd = new byte[24];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(rnd);
            _token = Convert.ToBase64String(rnd);
            WriteInfo();
            _running = true;
            _thread = new Thread(AcceptLoop) { IsBackground = true, Name = "Tezgah AI" };
            _thread.Start();
            Log.Info($"AI baglantisi acildi: 127.0.0.1:{_port}");
        }

        public static void Stop()
        {
            if (!_running) return;
            _running = false;
            try { _listener?.Stop(); } catch { }
            _listener = null;
            try { File.Delete(AiWire.InfoPath); } catch { }
            Log.Info("AI baglantisi kapandi");
        }

        private static void WriteInfo()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AiWire.InfoPath));
            var info = new Dictionary<string, object>
            {
                ["port"] = _port,
                ["token"] = _token,
                ["pid"] = System.Diagnostics.Process.GetCurrentProcess().Id,
                ["addin_version"] = AddIn.Version,
            };
            File.WriteAllText(AiWire.InfoPath, Json.Write(info), new UTF8Encoding(false));
        }

        private static void AcceptLoop()
        {
            while (_running)
            {
                TcpClient c;
                try { c = _listener.AcceptTcpClient(); }
                catch { if (!_running) return; continue; }
                var t = new Thread(() => Serve(c)) { IsBackground = true, Name = "Tezgah AI istek" };
                t.Start();
            }
        }

        private static void Serve(TcpClient c)
        {
            using (c)
            {
                Dictionary<string, object> reply;
                try
                {
                    NetworkStream ns = c.GetStream();
                    c.ReceiveTimeout = 15000;
                    string line = AiWire.ReadLine(ns);
                    reply = line == null ? AiWire.Fail("Bos istek") : Dispatch(Json.Obj(Json.Parse(line)));
                    byte[] data = new UTF8Encoding(false).GetBytes(Json.Write(reply) + "\n");
                    ns.Write(data, 0, data.Length);
                }
                catch (Exception ex) { Log.Error("AI istek hatasi", ex); }
            }
        }

        private static Dictionary<string, object> Dispatch(Dictionary<string, object> req)
        {
            if (!string.Equals(Json.Str(req, "token", ""), _token, StringComparison.Ordinal))
                return AiWire.Fail("Gecersiz anahtar (token). Kopru ai.json dosyasini yeniden okuyacak; tekrar deneyin.");
            string tool = Json.Str(req, "tool", "");
            AiTools.Def def = AiTools.Find(tool);
            if (def == null) return AiWire.Fail("Bilinmeyen arac: " + tool);
            var args = Json.Obj(req.TryGetValue("args", out object a) ? a : null);
            int timeoutMs = (int)Math.Max(5, Math.Min(3600, Json.Num(args, "timeout_s", 120))) * 1000;

            // 0 = queued, 1 = started on the UI thread, 2 = abandoned by a timeout (must never run later).
            var state = new int[1];
            Func<Dictionary<string, object>> work = () =>
            {
                if (Interlocked.CompareExchange(ref state[0], 1, 0) != 0) return AiWire.Fail("Istek zaman asimi nedeniyle iptal edildi.");
                AddIn addIn = AddIn.Instance;
                if (addIn == null) return AiWire.Fail("Eklenti kapaniyor.");
                if (addIn.Busy) return AiWire.Fail("SOLIDWORKS su an bir eklenti komutu calistiriyor; bitince tekrar deneyin.");
                addIn.Busy = true;
                try
                {
                    if (def.Writes) Log.Info("AI yazma araci: " + tool + " " + Json.Write(args));
                    else Log.Info("AI araci: " + tool);
                    return new Dictionary<string, object> { ["ok"] = true, ["result"] = AiHandlers.Run(addIn, tool, args) };
                }
                catch (AiHandlers.ToolError ex) { return AiWire.Fail(ex.Message); }
                catch (Exception ex)
                {
                    Log.Error("AI arac hatasi " + tool, ex);
                    return AiWire.Fail(ex.GetType().Name + ": " + ex.Message);
                }
                finally { addIn.Busy = false; }
            };

            IAsyncResult ar;
            try { ar = _ui.BeginInvoke(work); }
            catch (Exception ex) { return AiWire.Fail("SOLIDWORKS ana is parcacigina ulasilamadi: " + ex.Message); }
            if (!ar.AsyncWaitHandle.WaitOne(timeoutMs) && Interlocked.CompareExchange(ref state[0], 2, 0) == 0)
                return AiWire.Fail("Zaman asimi: SOLIDWORKS mesgul ya da acik bir pencere bekliyor. Istek calistirilmadi.");
            return (Dictionary<string, object>)_ui.EndInvoke(ar);   // started: wait for it to finish
        }
    }
}
