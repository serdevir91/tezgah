using System;
using System.IO;
using System.Reflection;
using System.Text;
using Tezgah.Shared;

namespace Tezgah.Mcp
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            var utf8 = new UTF8Encoding(false);
            var stdin = new StreamReader(Console.OpenStandardInput(), utf8);
            var stdout = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" };
            try
            {
                new McpServer { Version = System.Diagnostics.FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location).ProductVersion?.Split('+')[0] ?? "0.0.0" }.Run(stdin, stdout);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Tezgah.Mcp: " + ex);
                return 1;
            }
        }
    }
}
