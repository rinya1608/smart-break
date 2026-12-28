using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using static SmartBreak.App.AppText;
using Forms = System.Windows.Forms;

namespace SmartBreak.App;

internal sealed record BreakDisplay(string Id, string? Description, Rectangle Bounds, bool Primary, int Number)
{
    internal const string All = "all";
    internal string Label => FormatText(Primary ? "PrimaryMonitorLabel" : "MonitorLabel", Number,
        Description is null ? "" : $" · {Description}", Bounds.Width, Bounds.Height);

    internal static BreakDisplay[] Read()
    {
        return Forms.Screen.AllScreens
            .OrderByDescending(screen => screen.Primary)
            .ThenBy(screen => screen.Bounds.X)
            .ThenBy(screen => screen.Bounds.Y)
            .Select(Create)
            .ToArray();
    }

    private static BreakDisplay Create(Forms.Screen screen, int index)
    {
        var device = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        bool found = EnumDisplayDevices(screen.DeviceName, 0, ref device, GetDeviceInterfaceName);
        string id = found && !string.IsNullOrEmpty(device.Id) ? device.Id : screen.DeviceName;
        string? description = found && !string.IsNullOrWhiteSpace(device.Description) ? device.Description : null;
        return new BreakDisplay(id, description, screen.Bounds, screen.Primary, index + 1);
    }

    private const uint GetDeviceInterfaceName = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        internal int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        internal string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string Description;
        internal uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string Key;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string adapter, uint index, ref DisplayDevice device, uint flags);
}
