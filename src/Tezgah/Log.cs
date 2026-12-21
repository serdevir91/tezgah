using System;
using System.IO;
using System.Text;

namespace Tezgah
{
    /// <summary>Plain file log in %LOCALAPPDATA%\Tezgah\logs. No third-party logger, so no assembly clash inside sldworks.exe.</summary>
    internal static class Log
    {
        private static readonly object Gate = new object();

        public static string Dir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tezgah", "logs");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string FilePath => Path.Combine(Dir, "eklenti-" + DateTime.Now.ToString("yyyyMMdd") + ".log");

        public static void Info(string msg) => Write("INFO", msg);

        public static void Error(string msg, Exception ex = null) =>
            Write("ERROR", ex == null ? msg : msg + " | " + ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace);

        private static void Write(string level, string msg)
        {
            try
            {
                lock (Gate)
                {
                    File.AppendAllText(FilePath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + level + " " + msg + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch
            {
                // logging must never break SOLIDWORKS
            }
        }
    }
}
