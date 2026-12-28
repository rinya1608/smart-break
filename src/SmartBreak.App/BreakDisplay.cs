using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace SmartBreak.App;

internal sealed record BreakDisplay(string Id, string Label, Rectangle Bounds, bool Primary)
{
    internal const string All = "all";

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
        string name = found && !string.IsNullOrWhiteSpace(device.Description) ? $" · {device.Description}" : "";
        var bounds = screen.Bounds;
        string label = $"Монитор {index + 1}{name} · {bounds.Width} × {bounds.Height}";
        if (screen.Primary)
        {
            label += " (основной)";
        }
        return new BreakDisplay(id, label, bounds, screen.Primary);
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
