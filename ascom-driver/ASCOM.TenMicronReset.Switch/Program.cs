using System;

namespace ASCOM.TenMicronReset
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            return LocalServer.Run(args);
        }
    }
}
