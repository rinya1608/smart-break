namespace SmartBreak.Core;

public enum BrowserMeetingState : byte { Idle, Joining, Meeting }

public readonly record struct MeetingStatus(bool Connected, bool Joining, bool InMeeting, bool ConnectionLost)
{
    public bool IsProtected => Joining || InMeeting || ConnectionLost;
}

public sealed class MeetingReports
{
    private static readonly TimeSpan ReportLifetime = TimeSpan.FromSeconds(20);
    private readonly Dictionary<Guid, (BrowserMeetingState State, DateTimeOffset ExpiresAt)> reports = [];

    public void Update(Guid source, BrowserMeetingState state, DateTimeOffset now)
    {
        reports[source] = (state, now + ReportLifetime);
    }

    public MeetingStatus GetStatus(DateTimeOffset now)
    {
        DropExpired(now, keepMeetings: true);
        return new(
            reports.Values.Any(report => report.ExpiresAt > now),
            reports.Values.Any(report => report.ExpiresAt > now && report.State == BrowserMeetingState.Joining),
            reports.Values.Any(report => report.ExpiresAt > now && report.State == BrowserMeetingState.Meeting),
            reports.Values.Any(report => report.ExpiresAt <= now && report.State == BrowserMeetingState.Meeting));
    }

    public void ClearLostMeetings(DateTimeOffset now) => DropExpired(now, keepMeetings: false);

    private void DropExpired(DateTimeOffset now, bool keepMeetings)
    {
        foreach (var (source, report) in reports)
        {
            if (report.ExpiresAt <= now && (!keepMeetings || report.State != BrowserMeetingState.Meeting))
            {
                reports.Remove(source);
            }
        }
    }
}
