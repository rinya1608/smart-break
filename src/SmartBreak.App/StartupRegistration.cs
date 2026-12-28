using System;
using Microsoft.Win32;

namespace SmartBreak.App;

internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SmartBreak";

    internal static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string command && !string.IsNullOrWhiteSpace(command);
    }

    internal static void SetEnabled(bool enable)
    {
        if (!enable)
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
            return;
        }

        string executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("Не удалось определить путь к SmartBreak.");
        string command = $"\"{executable}\"";
        if (command.Length > 260)
        {
            throw new InvalidOperationException("Путь к SmartBreak слишком длинный для автозапуска Windows.");
        }

        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        run.SetValue(ValueName, command, RegistryValueKind.String);
    }
}
