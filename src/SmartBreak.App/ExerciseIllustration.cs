using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using SmartBreak.Core;

namespace SmartBreak.App;

public sealed class ExerciseIllustration : FrameworkElement
{
    private const double StageWidth = 320;
    private const double StageHeight = 148;
    private static readonly Brush Skin = Paint(199, 215, 229);
    private static readonly Brush Shade = Paint(137, 161, 181);
    private static readonly Brush Hair = Paint(58, 76, 96);
    private static readonly Brush Shirt = Paint(63, 85, 105);
    private static readonly Brush Halo = Paint(35, 54, 65);
    private static readonly Brush Ink = Paint(34, 49, 64);
    private static readonly Pen Seam = Line(Paint(127, 154, 173), 1.5);
    private static readonly Pen Accent = Line(Paint(141, 241, 193), 2);
    private static readonly Pen Limb = Line(Shade, 10);
    private static readonly Pen Torso = Line(Shirt, 21);
    private static readonly Geometry Profile = Shape(
        "M138,43 C135,28 143,16 158,14 C174,12 185,18 189,29 L191,42 L198,49 Q201,52 197,55 L192,56 L191,64 Q189,71 181,72 L166,72 C152,72 140,58 138,43 Z");
    private static readonly Geometry ProfileHair = Shape(
        "M138,46 C133,32 137,20 150,15 C165,9 181,14 188,27 Q179,33 169,28 C162,26 155,31 154,43 L151,56 Q142,54 138,46 Z");
    private static readonly Geometry SideShirt = Shape(
        "M108,141 L112,122 C115,105 126,93 146,87 L154,86 Q167,93 180,87 C196,93 203,108 206,127 L209,141 Z");
    private static readonly Geometry FrontShirt = Shape(
        "M98,141 L103,115 C107,98 124,90 147,85 L173,85 C196,90 213,98 217,115 L222,141 Z");
    private static readonly Geometry FrontHair = Shape(
        "M131,43 C129,22 143,12 160,12 C179,12 191,25 189,42 C180,38 176,27 170,26 C161,34 143,35 131,43 Z");
    private static readonly Geometry BackHair = Shape(
        "M132,48 C127,31 134,20 148,15 C165,9 180,14 186,24 C192,34 190,47 185,59 L179,62 Q175,71 160,71 Q146,71 141,63 L136,59 Z");
    private static readonly Geometry LeftBlade = Shape(
        "M122,102 C129,98 138,98 146,102 C143,111 140,120 132,124 Q128,116 122,102");
    private static readonly Geometry RightBlade = Shape(
        "M198,102 C191,98 182,98 174,102 C177,111 180,120 188,124 Q192,116 198,102");
    private static readonly Geometry DistantHills = Shape(
        "M109,100 L139,68 L155,83 L178,56 L211,100");
    private static readonly Geometry Eye = Shape(
        "M109,73 Q160,31 211,73 Q160,115 109,73 Z");

    private readonly DispatcherTimer frames = new(DispatcherPriority.Render)
    {
        Interval = TimeSpan.FromMilliseconds(33)
    };
    private ExerciseCue? cue;
    private long syncedAt;

    public ExerciseIllustration()
    {
        frames.Tick += (_, _) => InvalidateVisual();
        Loaded += (_, _) => UpdateTimer();
        Unloaded += (_, _) => frames.Stop();
        IsVisibleChanged += (_, _) => UpdateTimer();
    }

    internal void SetCue(ExerciseCue? value)
    {
        cue = value;
        syncedAt = Stopwatch.GetTimestamp();
        UpdateTimer();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (cue is not { } active || RenderSize.Width <= 0 || RenderSize.Height <= 0)
        {
            return;
        }

        var scale = Math.Min(RenderSize.Width / StageWidth, RenderSize.Height / StageHeight);
        dc.PushTransform(new TranslateTransform((RenderSize.Width - StageWidth * scale) / 2,
            (RenderSize.Height - StageHeight * scale) / 2));
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.DrawEllipse(Halo, null, new Point(160, 73), 72, 69);
        double seconds = Math.Min(ExerciseGuide.SecondsPerMovement,
            active.ElapsedSeconds + Stopwatch.GetElapsedTime(syncedAt).TotalSeconds);
        switch (active.Movement)
        {
            case ExerciseMovement.HeadRetraction:
                DrawRetraction(dc, Pulse(seconds));
                break;
            case ExerciseMovement.HeadTurn:
                DrawTurn(dc, Math.Sin(seconds * Math.Tau * 2 / ExerciseGuide.SecondsPerMovement));
                break;
            case ExerciseMovement.ShoulderBladeSqueeze:
                DrawShoulders(dc, Pulse(seconds));
                break;
            case ExerciseMovement.LookIntoDistance:
                DrawDistance(dc);
                break;
            case ExerciseMovement.SlowBlink:
                DrawBlink(dc, Math.Pow(Pulse(seconds), 8));
                break;
            case ExerciseMovement.MindfulBreathing:
                DrawBreathing(dc, Pulse(seconds));
                break;
            case ExerciseMovement.SeatedAwareness:
                DrawSeatedAwareness(dc);
                break;
            case ExerciseMovement.HeelRaise:
                DrawHeels(dc, Pulse(seconds));
                break;
            case ExerciseMovement.KneeExtension:
                DrawKneeExtension(dc, Math.Sin(seconds * Math.Tau * 2 / ExerciseGuide.SecondsPerMovement));
                break;
            case ExerciseMovement.SeatedBackRound:
                DrawBackRound(dc, Pulse(seconds));
                break;
            case ExerciseMovement.SeatedSideBend:
                DrawSideBend(dc, Math.Sin(seconds * Math.Tau * 2 / ExerciseGuide.SecondsPerMovement));
                break;
        }
        dc.Pop();
        dc.Pop();
    }

    private void UpdateTimer()
    {
        if (IsLoaded && IsVisible &&
            cue is { Movement: not (ExerciseMovement.LookIntoDistance or ExerciseMovement.SeatedAwareness) })
        {
            frames.Start();
        }
        else
        {
            frames.Stop();
        }
    }

    private static void DrawRetraction(DrawingContext dc, double amount)
    {
        dc.DrawRoundedRectangle(Shade, null, new Rect(148, 48, 23, 48), 9, 9);
        dc.DrawGeometry(Shirt, null, SideShirt);
        dc.DrawLine(Seam, new Point(146, 111), new Point(147, 140));
        dc.PushTransform(new TranslateTransform(-9 * amount, 0));
        dc.DrawGeometry(Skin, null, Profile);
        dc.DrawGeometry(Hair, null, ProfileHair);
        dc.DrawEllipse(Shade, null, new Point(154, 47), 5, 6);
        dc.DrawEllipse(Ink, null, new Point(182, 40), 2.4, 1.5);
        dc.DrawLine(Seam, new Point(183, 60), new Point(190, 60));
        dc.Pop();
        DrawArrow(dc, 245, 220, 48);
    }

    private static void DrawTurn(DrawingContext dc, double amount)
    {
        dc.DrawRoundedRectangle(Shade, null, new Rect(147, 61, 26, 34), 10, 10);
        dc.DrawGeometry(Shirt, null, FrontShirt);
        dc.DrawLine(Seam, new Point(127, 117), new Point(126, 141));
        dc.DrawLine(Seam, new Point(193, 117), new Point(194, 141));
        dc.PushTransform(new TranslateTransform(4 * amount, 0));
        dc.DrawEllipse(Shade, null, new Point(131, 53), 5 + 2 * amount, 7);
        dc.DrawEllipse(Shade, null, new Point(189, 53), 5 - 2 * amount, 7);
        dc.DrawEllipse(Skin, null, new Point(160, 47), 30 - 2 * Math.Abs(amount), 34);
        dc.DrawGeometry(Hair, null, FrontHair);
        double face = 12 * amount;
        dc.DrawEllipse(Ink, null, new Point(148 + face, 46), 2.7 - amount, 1.6);
        dc.DrawEllipse(Ink, null, new Point(172 + face, 46), 2.7 + amount, 1.6);
        dc.DrawLine(Seam, new Point(160 + face, 49), new Point(160 + 15 * amount, 58));
        dc.DrawLine(Seam, new Point(155 + face, 66), new Point(165 + face, 66));
        dc.Pop();
        if (amount <= 0.15)
        {
            DrawArrow(dc, 114, 94, 48);
        }
        if (amount >= -0.15)
        {
            DrawArrow(dc, 206, 226, 48);
        }
    }

    private static void DrawShoulders(DrawingContext dc, double amount)
    {
        dc.DrawRoundedRectangle(Shade, null, new Rect(146, 55, 28, 42), 9, 9);
        dc.DrawEllipse(Skin, null, new Point(131, 48), 5, 8);
        dc.DrawEllipse(Skin, null, new Point(189, 48), 5, 8);
        dc.DrawGeometry(Hair, null, BackHair);
        dc.DrawGeometry(Shirt, null, FrontShirt);
        dc.DrawLine(Seam, new Point(160, 96), new Point(160, 132));
        dc.PushTransform(new TranslateTransform(7 * amount, 0));
        dc.DrawGeometry(null, Accent, LeftBlade);
        dc.Pop();
        dc.PushTransform(new TranslateTransform(-7 * amount, 0));
        dc.DrawGeometry(null, Accent, RightBlade);
        dc.Pop();
        DrawArrow(dc, 90, 114, 108);
        DrawArrow(dc, 230, 206, 108);
    }

    private static void DrawDistance(DrawingContext dc)
    {
        dc.DrawRoundedRectangle(Ink, Seam, new Rect(101, 34, 118, 79), 8, 8);
        dc.DrawEllipse(Skin, null, new Point(139, 55), 7, 7);
        dc.DrawGeometry(Shirt, Accent, DistantHills);
        dc.DrawLine(Seam, new Point(109, 100), new Point(211, 100));
    }

    private static void DrawBlink(DrawingContext dc, double amount)
    {
        dc.PushTransform(new ScaleTransform(1, 1 - 0.94 * amount, 160, 73));
        dc.DrawGeometry(Skin, Accent, Eye);
        dc.DrawEllipse(Shirt, null, new Point(160, 73), 16, 16);
        dc.DrawEllipse(Ink, null, new Point(160, 73), 8, 8);
        dc.DrawEllipse(Skin, null, new Point(164, 68), 3, 3);
        dc.Pop();
    }

    private static void DrawBreathing(DrawingContext dc, double amount)
    {
        var center = new Point(160, 73);
        dc.DrawEllipse(null, Seam, center, 47, 47);
        double radius = 23 + 16 * amount;
        dc.DrawEllipse(Shirt, Accent, center, radius, radius);
        dc.DrawEllipse(Skin, null, center, 4, 4);
    }

    private static void DrawSeatedAwareness(DrawingContext dc)
    {
        DrawChairSide(dc);
        var hip = new Point(139, 93);
        DrawLeg(dc, hip, new Point(181, 97), 0);
        DrawSeatedTorso(dc, hip, 0);
        dc.DrawLine(Accent, new Point(123, 106), new Point(158, 106));
        dc.DrawLine(Accent, new Point(175, 134), new Point(201, 134));
    }

    private static void DrawHeels(DrawingContext dc, double amount)
    {
        DrawChairSide(dc);
        var hip = new Point(139, 93);
        var knee = new Point(181, 94 - 8 * amount);
        var heel = new Point(182, 128 - 10 * amount);
        dc.DrawLine(Limb, hip, knee);
        dc.DrawLine(Limb, knee, heel);
        dc.DrawLine(Accent, heel, new Point(199, 128));
        DrawSeatedTorso(dc, hip, 0);
    }

    private static void DrawKneeExtension(DrawingContext dc, double amount)
    {
        DrawChairSide(dc);
        var hip = new Point(139, 93);
        DrawLeg(dc, hip, new Point(174, 95), Math.Max(0, -amount));
        DrawLeg(dc, hip, new Point(182, 97), Math.Max(0, amount));
        DrawSeatedTorso(dc, hip, 0);
    }

    private static void DrawLeg(DrawingContext dc, Point hip, Point knee, double extension)
    {
        double angle = extension * Math.PI * 0.44;
        var heel = new Point(knee.X + 33 * Math.Sin(angle), knee.Y + 33 * Math.Cos(angle));
        dc.DrawLine(Limb, hip, knee);
        dc.DrawLine(Limb, knee, heel);
        dc.DrawLine(Accent, heel, new Point(heel.X + 13, heel.Y));
    }

    private static void DrawBackRound(DrawingContext dc, double amount)
    {
        DrawChairSide(dc);
        var hip = new Point(139, 93);
        DrawLeg(dc, hip, new Point(181, 97), 0);
        DrawSeatedTorso(dc, hip, amount);
    }

    private static void DrawChairSide(DrawingContext dc)
    {
        dc.DrawRoundedRectangle(Hair, null, new Rect(114, 55, 10, 52), 4, 4);
        dc.DrawRoundedRectangle(Hair, null, new Rect(114, 100, 54, 8), 3, 3);
        dc.DrawLine(Seam, new Point(120, 108), new Point(120, 133));
        dc.DrawLine(Seam, new Point(163, 108), new Point(163, 133));
        dc.DrawLine(Seam, new Point(108, 134), new Point(229, 134));
    }

    private static void DrawSeatedTorso(DrawingContext dc, Point hip, double rounding)
    {
        var shoulders = new Point(138 + 17 * rounding, 63 + 4 * rounding);
        var head = new Point(shoulders.X + 3 + 5 * rounding, shoulders.Y - 19);
        var spine = new StreamGeometry();
        using (var path = spine.Open())
        {
            path.BeginFigure(hip, isFilled: false, isClosed: false);
            path.QuadraticBezierTo(new Point(139 - 15 * rounding, 69), shoulders, isStroked: true, isSmoothJoin: true);
        }
        dc.DrawGeometry(null, Torso, spine);
        dc.DrawGeometry(null, Seam, spine);
        dc.DrawEllipse(Skin, null, head, 12, 14);
    }

    private static void DrawSideBend(DrawingContext dc, double amount)
    {
        dc.DrawRoundedRectangle(Hair, null, new Rect(131, 99, 58, 8), 3, 3);
        dc.DrawLine(Limb, new Point(144, 98), new Point(142, 128));
        dc.DrawLine(Limb, new Point(176, 98), new Point(178, 128));
        dc.DrawLine(Seam, new Point(125, 134), new Point(195, 134));
        dc.PushTransform(new RotateTransform(17 * amount, 160, 98));
        dc.DrawRoundedRectangle(Shirt, null, new Rect(134, 57, 52, 45), 15, 15);
        dc.DrawLine(Seam, new Point(160, 63), new Point(160, 95));
        dc.DrawEllipse(Skin, null, new Point(160, 40), 13, 16);
        dc.Pop();
    }

    private static void DrawArrow(DrawingContext dc, double from, double to, double y)
    {
        double back = to - Math.Sign(to - from) * 5;
        dc.DrawLine(Accent, new Point(from, y), new Point(to, y));
        dc.DrawLine(Accent, new Point(back, y - 4), new Point(to, y));
        dc.DrawLine(Accent, new Point(back, y + 4), new Point(to, y));
    }

    private static double Pulse(double seconds) =>
        (1 - Math.Cos(seconds * Math.Tau * 3 / ExerciseGuide.SecondsPerMovement)) / 2;

    private static Brush Paint(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static Pen Line(Brush brush, double width)
    {
        var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    private static Geometry Shape(string data)
    {
        var shape = Geometry.Parse(data);
        shape.Freeze();
        return shape;
    }
}
