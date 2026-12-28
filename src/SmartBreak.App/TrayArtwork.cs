using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;

namespace SmartBreak.App;

internal static class TrayArtwork
{
    private static readonly ushort[] Digits =
    [
        0b111_101_101_101_111,
        0b010_110_010_010_111,
        0b111_001_111_100_111,
        0b111_001_111_001_111,
        0b101_101_111_001_001,
        0b111_100_111_001_111,
        0b111_100_111_101_111,
        0b111_001_010_010_010,
        0b111_101_111_101_111,
        0b111_101_111_001_111
    ];

    public static Icon Create(Color accent, int? minutes = null)
    {
        using var bitmap = new Bitmap(32, 32);
        using var canvas = Graphics.FromImage(bitmap);
        canvas.SmoothingMode = SmoothingMode.AntiAlias;
        using var background = new SolidBrush(Color.FromArgb(26, 28, 37));
        using var accentBrush = new SolidBrush(accent);
        if (minutes is { } count)
        {
            canvas.FillRectangle(background, 1, 3, 30, 26);
            DrawMinutes(canvas, accentBrush, count.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            canvas.FillEllipse(background, 1, 1, 30, 30);
            using var accentPen = new Pen(accent, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            canvas.DrawArc(accentPen, 5, 5, 22, 22, -85, 305);
            canvas.DrawLines(accentPen, [new Point(16, 11), new Point(16, 17), new Point(20, 19)]);
            canvas.FillEllipse(accentBrush, 20, 4, 5, 5);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static void DrawMinutes(Graphics canvas, Brush brush, string minutes)
    {
        const int rows = 5;
        const int columns = 3;
        const int cellHeight = 4;
        int cellWidth = minutes.Length < 3 ? 4 : 2;
        int digitWidth = columns * cellWidth;
        int gap = cellWidth;
        int width = minutes.Length * digitWidth + (minutes.Length - 1) * gap;
        int x = (32 - width) / 2;
        int y = (32 - rows * cellHeight) / 2;

        canvas.SmoothingMode = SmoothingMode.None;
        foreach (char digit in minutes)
        {
            int pattern = Digits[digit - '0'];
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    int bit = (rows - row - 1) * columns + (columns - column - 1);
                    if ((pattern & (1 << bit)) != 0)
                    {
                        canvas.FillRectangle(brush, x + column * cellWidth, y + row * cellHeight, cellWidth, cellHeight);
                    }
                }
            }
            x += digitWidth + gap;
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}
