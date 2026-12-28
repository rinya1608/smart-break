namespace SmartBreak.Core;

public enum BreakKind { Short, Long }
public enum BreakPhase { Working, Warning, Deferred, Resting }

public readonly record struct BreakStatus(
    BreakPhase Phase, BreakKind Kind, TimeSpan Remaining, TimeSpan RestDuration, bool CanPostpone,
    long BreakNumber, long ShortBreakNumber);

public sealed class BreakSchedule
{
    private static readonly TimeSpan WarningTime = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan PostponeTime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AfterMeetingTime = TimeSpan.FromMinutes(1);

    private BreakSettings settings;
    private DateTimeOffset dueAt;
    private DateTimeOffset? restEndsAt;
    private TimeSpan? remainingRest;
    private TimeSpan restDuration;
    private BreakKind kind;
    private int shortBreaksCompleted;
    private long breakNumber;
    private long shortBreakNumber;
    private bool usedPostpone;
    private bool suppressed;
    private bool breakOwed;

    public BreakSchedule(BreakSettings settings, DateTimeOffset now)
    {
        this.settings = settings;
        StartWork(now);
    }

    public void Reset(DateTimeOffset now)
    {
        shortBreaksCompleted = 0;
        breakNumber = 0;
        shortBreakNumber = 0;
        StartWork(now);
    }

    public BreakStatus Tick(DateTimeOffset now)
    {
        if (restEndsAt is { } end && now >= end)
        {
            CompleteRest(now);
        }

        if (restEndsAt is { } activeEnd)
        {
            return Status(BreakPhase.Resting, activeEnd - now, restDuration, !usedPostpone);
        }

        if (now >= dueAt)
        {
            if (suppressed)
            {
                breakOwed = true;
                return Status(BreakPhase.Deferred, TimeSpan.Zero, CurrentRestDuration(), false);
            }

            var duration = remainingRest ?? CurrentRestDuration();
            restDuration = remainingRest.HasValue ? restDuration : duration;
            remainingRest = null;
            restEndsAt = now + duration;
            return Status(BreakPhase.Resting, duration, restDuration, !usedPostpone);
        }

        var remaining = dueAt - now;
        var phase = remaining <= WarningTime ? BreakPhase.Warning : BreakPhase.Working;
        return Status(phase, remaining, CurrentRestDuration(),
            phase == BreakPhase.Warning && !suppressed && !usedPostpone);
    }

    public void SetSuppressed(bool value, DateTimeOffset now)
    {
        if (suppressed == value)
        {
            return;
        }

        suppressed = value;
        if (value && restEndsAt is { } end)
        {
            if (now >= end)
            {
                CompleteRest(now);
            }
            else
            {
                remainingRest = end - now;
                restEndsAt = null;
                dueAt = now;
                breakOwed = true;
            }
        }
        else if (!value && (breakOwed || now >= dueAt))
        {
            breakOwed = true;
            dueAt = now + AfterMeetingTime;
        }
    }

    public void Postpone(DateTimeOffset now)
    {
        if (Tick(now).CanPostpone)
        {
            usedPostpone = true;
            DeferRest(now);
        }
    }

    public void EmergencyExit(DateTimeOffset now)
    {
        if (Tick(now).Phase == BreakPhase.Resting)
        {
            usedPostpone = true;
            DeferRest(now);
        }
    }

    public void StartNow(DateTimeOffset now, BreakKind? requestedKind = null)
    {
        if (!suppressed && restEndsAt is null)
        {
            if (requestedKind is { } requested && requested != kind)
            {
                kind = requested;
                remainingRest = null;
            }
            dueAt = now;
        }
    }

    public void UpdateSettings(BreakSettings updated, DateTimeOffset now)
    {
        if (restEndsAt is null && dueAt > now && !breakOwed && !usedPostpone)
        {
            dueAt += updated.WorkDuration - settings.WorkDuration;
            kind = NextKind(updated);
        }

        settings = updated;
    }

    private void CompleteRest(DateTimeOffset now)
    {
        shortBreaksCompleted = kind == BreakKind.Long ? 0 : shortBreaksCompleted + 1;
        breakNumber++;
        if (kind == BreakKind.Short)
        {
            shortBreakNumber++;
        }
        StartWork(now);
    }

    private void StartWork(DateTimeOffset now)
    {
        kind = NextKind(settings);
        dueAt = now + settings.WorkDuration;
        restEndsAt = null;
        remainingRest = null;
        usedPostpone = false;
        breakOwed = false;
    }

    private void DeferRest(DateTimeOffset now)
    {
        if (restEndsAt is { } end)
        {
            remainingRest = end - now;
            restEndsAt = null;
        }

        breakOwed = false;
        dueAt = now + PostponeTime;
    }

    private BreakKind NextKind(BreakSettings value) =>
        shortBreaksCompleted + 1 >= value.LongEvery ? BreakKind.Long : BreakKind.Short;

    private TimeSpan CurrentRestDuration() => remainingRest.HasValue ? restDuration : settings.RestDuration(kind);

    private BreakStatus Status(BreakPhase phase, TimeSpan remaining, TimeSpan duration, bool canPostpone) =>
        new(phase, kind, remaining, duration, canPostpone, breakNumber, shortBreakNumber);
}
