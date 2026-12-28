using System;
using System.IO;
using System.Threading;

namespace SmartBreak.App;

internal static class Program
{
    [STAThread]
    internal static int Main(string[] args)
    {
        if (args.Length > 0 && args[0].StartsWith("chrome-extension://", StringComparison.Ordinal))
        {
            try
            {
                BrowserBridge.RunNativeHost(Console.OpenStandardInput(), Console.OpenStandardOutput());
                return 0;
            }
            catch (IOException)
            {
                return 1;
            }
        }

        bool openSettings = Array.Exists(args, arg => arg == "--settings");
        using var instance = new Mutex(initiallyOwned: true, "Local\\" + BrowserBridge.InstanceName, out bool first);
        if (!first)
        {
            return !openSettings || SettingsActivation.Request() ? 0 : 1;
        }

        try
        {
            return new SmartBreakApplication(openSettings).Run();
        }
        finally
        {
            instance.ReleaseMutex();
        }
    }
}
