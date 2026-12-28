namespace SmartBreak.Core;

public sealed record BreakSettings
{
    public int WorkMinutes { get; init; } = 45;
    public int ShortMinutes { get; init; } = 3;
    public int LongMinutes { get; init; } = 10;
    public int LongEvery { get; init; } = 4;
    public string? BreakMonitor { get; init; }
    public bool ShowTrayCountdown { get; init; } = true;
    public string Language { get; init; } = "ru";

    public bool IsValid =>
        WorkMinutes is >= 1 and <= 240 &&
        ShortMinutes is >= 1 and <= 120 &&
        LongMinutes is >= 1 and <= 120 &&
        LongEvery is >= 1 and <= 24;

    public TimeSpan WorkDuration => TimeSpan.FromMinutes(WorkMinutes);
    public TimeSpan RestDuration(BreakKind kind) =>
        TimeSpan.FromMinutes(kind == BreakKind.Long ? LongMinutes : ShortMinutes);
}
