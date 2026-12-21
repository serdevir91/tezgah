using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SolidWorks.Interop.swpublished;

namespace Tezgah
{
    /// <summary>SOLIDWORKS add-in entry point. Registered with "RegAsm /codebase" (see kur.bat).</summary>
    [ComVisible(true)]
    [Guid(AddInGuid)]
    [ProgId("Tezgah.AddIn")]
    public class AddIn : ISwAddin
    {
        public const string AddInGuid = "B9A741D5-E2F6-4BF2-AF3E-528C656C40D2";
        internal const string Title = "TEZGAH";
        internal const string Description = "TEZGAH: SOLIDWORKS manufacturing tools and AI connection (beta)";
        private const int MainGroupId = 7301;

#if INTEROP_EMBED
        internal const string InteropMode = "embed";
#else
        internal const string InteropMode = "copy";
#endif

        internal static AddIn Instance;
        internal SldWorks App;
        internal int Cookie;
        private ICommandManager _cmdMgr;
        private readonly List<int> _tabDocTypes = new List<int>();
        internal readonly Dictionary<string, int> EventCounts = new Dictionary<string, int>();
        internal DocEvents Docs;
        internal volatile bool Busy;   // a ribbon command or AI tool is running on the UI thread

        // ---------------- ISwAddin ----------------

        public bool ConnectToSW(object ThisSW, int Cookie)
        {
            try
            {
                Instance = this;
                App = (SldWorks)ThisSW;
                this.Cookie = Cookie;
                Log.Info($"ConnectToSW started. Version {Version}, interop {InteropMode}, SW {SafeRevision()}");
                App.SetAddinCallbackInfo2(0, this, Cookie);
                _cmdMgr = App.GetCommandManager(Cookie);
                // each part on its own: one failure must not hide the whole add-in
                try { Ribbon.Create(_cmdMgr, MainGroupId, _tabDocTypes); } catch (Exception ex) { Log.Error("Could not create the ribbon tab", ex); }
                try { Docs = new DocEvents(this); Docs.Attach(); } catch (Exception ex) { Log.Error("Could not attach document events", ex); }
                try { if (AiServer.EnabledSetting) AiServer.Start(); } catch (Exception ex) { Log.Error("AI server did not start", ex); }
                Log.Info("ConnectToSW done");
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("ConnectToSW error", ex);
                return false;
            }
        }

        public bool DisconnectFromSW()
        {
            try
            {
                AiServer.Stop();
                Docs?.Detach();
                Ribbon.Remove(_cmdMgr, MainGroupId, _tabDocTypes);
                Log.Info("DisconnectFromSW");
            }
            catch (Exception ex)
            {
                Log.Error("DisconnectFromSW error", ex);
            }
            finally
            {
                if (_cmdMgr != null) Marshal.ReleaseComObject(_cmdMgr);
                _cmdMgr = null;
                App = null;
                Instance = null;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            return true;
        }

        // ---------------- Ribbon callbacks (called by name through IDispatch) ----------------

        public void Cmd(string arg)
        {
            CmdDef def = null;
            try
            {
                if (int.TryParse(arg, out int i) && i >= 0 && i < Commands.All.Count) def = Commands.All[i];
                if (def == null) { Log.Error("Unknown command: " + arg); return; }
                Log.Info("Command: " + def.Title);
                if (Busy && def.Kind == CmdKind.Macro) { Msg("Another operation is running; try again when it finishes.", swMessageBoxIcon_e.swMbWarning); return; }
                switch (def.Kind)
                {
                    case CmdKind.Macro:
                        Busy = true;
                        try { MacroRunner.RunFromRibbon(this, def.Macro); } finally { Busy = false; }
                        break;
                    case CmdKind.Settings: SettingsForm.Open(this, null); break;
                    case CmdKind.Ai: SettingsForm.Open(this, SettingsForm.AiPage); break;
                    case CmdKind.SelfTest: SelfTest.Run(this); break;
                    case CmdKind.OpenLog: Shell(Log.FilePath); break;
                    case CmdKind.About:
                        Msg($"{Title} {Version}\nInterop: {InteropMode}\nSOLIDWORKS: {SafeRevision()}\nMacro folder: {MacroRunner.MacroDir() ?? "(not found)"}\nLog: {Log.FilePath}",
                            swMessageBoxIcon_e.swMbInformation);
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Error("Command error: " + (def?.Title ?? arg), ex);
                Msg("Error: " + ex.Message + "\nDetails in the log file: " + Log.FilePath, swMessageBoxIcon_e.swMbStop);
            }
        }

        public int CmdEnable(string arg) => 1;

        /// <summary>Rebuilds the ribbon after macros were added or removed in the settings window.</summary>
        internal void RefreshRibbon()
        {
            try
            {
                Ribbon.Remove(_cmdMgr, MainGroupId, _tabDocTypes);
                Ribbon.Create(_cmdMgr, MainGroupId, _tabDocTypes);
            }
            catch (Exception ex)
            {
                Log.Error("Could not refresh the ribbon", ex);
                Msg("Could not refresh the ribbon; the change shows after SOLIDWORKS restarts.", swMessageBoxIcon_e.swMbWarning);
            }
        }

        /// <summary>SOLIDWORKS main window, as owner for our dialogs.</summary>
        internal System.Windows.Forms.IWin32Window Owner()
        {
            try
            {
                var frame = (Frame)App.Frame();
                return new WindowHandle(new IntPtr(frame.GetHWndx64()));
            }
            catch { return null; }
        }

        private sealed class WindowHandle : System.Windows.Forms.IWin32Window
        {
            public WindowHandle(IntPtr h) { Handle = h; }
            public IntPtr Handle { get; }
        }

        // ---------------- helpers ----------------

        // AssemblyVersion stays 1.0.0.0 (RegAsm /codebase records it); the real version is the file version.
        internal static string Version => System.Diagnostics.FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location).FileVersion;

        internal string SafeRevision()
        {
            try { return App?.RevisionNumber() ?? "?"; } catch { return "?"; }
        }

        internal void Msg(string text, swMessageBoxIcon_e icon) =>
            App.SendMsgToUser2(text, (int)icon, (int)swMessageBoxBtn_e.swMbOk);

        internal void Count(string name)
        {
            lock (EventCounts) { EventCounts[name] = EventCounts.TryGetValue(name, out int n) ? n + 1 : 1; }
        }

        internal static void Shell(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) File.WriteAllText(path, "");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }

        // ---------------- COM registration (RegAsm /codebase runs these as admin) ----------------

        [ComRegisterFunction]
        public static void RegisterFunction(Type t)
        {
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\SolidWorks\Addins\{" + AddInGuid + "}"))
            {
                k.SetValue(null, 1, RegistryValueKind.DWord);   // 1 = load at startup for new users too
                k.SetValue("Description", Description);
                k.SetValue("Title", Title);
            }
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\SolidWorks\AddInsStartup\{" + AddInGuid + "}"))
                k.SetValue(null, 1, RegistryValueKind.DWord);
        }

        [ComUnregisterFunction]
        public static void UnregisterFunction(Type t)
        {
            try { Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\SolidWorks\Addins\{" + AddInGuid + "}", false); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\SolidWorks\AddInsStartup\{" + AddInGuid + "}", false); } catch { }
        }
    }
}
