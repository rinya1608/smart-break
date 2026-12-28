using System;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using static SmartBreak.App.AppText;

namespace SmartBreak.App;

internal static class BrowserRegistration
{
    private const string HostName = "ru.smartbreak.ktalk";
    private const string ExtensionOrigin = "chrome-extension://aeggmjbdikahlafjkpcojdfehbmgeicc/";

    public static void Register()
    {
        var executable = Environment.ProcessPath;
        if (!string.Equals(Path.GetFileName(executable), "SmartBreak.exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(Text("RunExeToConnectTalk"));
        }

        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmartBreak");
        Directory.CreateDirectory(folder);
        var manifest = Path.Combine(folder, "ktalk-host.json");
        var contents = JsonSerializer.Serialize(new
        {
            name = HostName,
            description = "SmartBreak call status for Kontur.Talk",
            path = executable,
            type = "stdio",
            allowed_origins = new[] { ExtensionOrigin }
        });
        File.WriteAllText(manifest + ".tmp", contents);
        File.Move(manifest + ".tmp", manifest, overwrite: true);

        RegisterBrowser(@"Software\Google\Chrome\NativeMessagingHosts", manifest);
        RegisterBrowser(@"Software\Microsoft\Edge\NativeMessagingHosts", manifest);
    }

    private static void RegisterBrowser(string branch, string manifest)
    {
        using var entry = Registry.CurrentUser.CreateSubKey($@"{branch}\{HostName}");
        entry.SetValue(string.Empty, manifest, RegistryValueKind.String);
    }
}
