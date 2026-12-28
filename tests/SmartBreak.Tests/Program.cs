using System.Text.Json;
using SmartBreak.Core;

var start = DateTimeOffset.UnixEpoch;
var defaults = new BreakSettings();
var legacySettings = JsonSerializer.Deserialize<BreakSettings>("""{"WorkMinutes":30}""");
Check(legacySettings is { Language: "ru", WorkMinutes: 30, IsValid: true },
    "settings saved before localization keep their values and use Russian");
var englishSettings = defaults with { Language = "en" };
Check(JsonSerializer.Deserialize<BreakSettings>(JsonSerializer.Serialize(englishSettings)) == englishSettings,
    "the selected interface language survives a settings round trip");

var schedule = new BreakSchedule(defaults, start);
var now = start;
for (int number = 1; number <= 5; number++)
{
    now += defaults.WorkDuration;
    var status = schedule.Tick(now);
    var kind = number == 4 ? BreakKind.Long : BreakKind.Short;
    Check(status.Phase == BreakPhase.Resting && status.Kind == kind, $"break {number} has the correct kind");
    Check(status.Remaining == defaults.RestDuration(kind), $"break {number} has the correct duration");
    Check(status.BreakNumber == number - 1, $"starting break {number} does not count it as completed");
    now += status.Remaining;
    Check(schedule.Tick(now).BreakNumber == number, $"break {number} counts as completed at its deadline");
    Check(schedule.Tick(now.AddSeconds(1)).BreakNumber == number, $"break {number} is counted once");
}

schedule = new BreakSchedule(defaults with { WorkMinutes = 12, ShortMinutes = 2, LongMinutes = 8, LongEvery = 2 }, start);
now = start.AddMinutes(11);
Check(schedule.Tick(now) is { Phase: BreakPhase.Warning, CanPostpone: true }, "warning is shown one minute before rest");
schedule.Postpone(now);
Check(schedule.Tick(now) is { BreakNumber: 0 } postponed && postponed.Remaining == TimeSpan.FromMinutes(5),
    "postponement lasts five minutes and does not complete the break");
now = now.AddMinutes(5);
Check(schedule.Tick(now) is { Phase: BreakPhase.Resting, CanPostpone: false }, "the postpone button stays unavailable");
schedule.Postpone(now);
Check(schedule.Tick(now).Phase == BreakPhase.Resting, "a second postponement has no effect");
now = now.AddMinutes(2);
schedule.Tick(now);

now = now.AddMinutes(11);
schedule.SetSuppressed(true, now);
now = now.AddMinutes(9);
Check(schedule.Tick(now) is { Phase: BreakPhase.Deferred, Kind: BreakKind.Long }, "the long break waits for a meeting");
schedule.SetSuppressed(false, now);
Check(schedule.Tick(now).Remaining == TimeSpan.FromMinutes(1), "the meeting leaves one minute before the pending break");
now = now.AddMinutes(1);
Check(schedule.Tick(now) is { Phase: BreakPhase.Resting, Kind: BreakKind.Long }, "the pending long break starts after the meeting");
now = now.AddMinutes(3);
schedule.SetSuppressed(true, now);
Check(schedule.Tick(now) is { Phase: BreakPhase.Deferred, BreakNumber: 1 },
    "a new meeting interrupts an active break without completing it");
now = now.AddMinutes(14);
schedule.SetSuppressed(false, now);
now = now.AddMinutes(1);
Check(schedule.Tick(now).Remaining == TimeSpan.FromMinutes(5), "the interrupted break keeps its remaining duration");
schedule.EmergencyExit(now);
Check(schedule.Tick(now) is { Phase: BreakPhase.Working, Kind: BreakKind.Long, CanPostpone: false, BreakNumber: 1 },
    "emergency exit preserves the long break without completing it");

schedule = new BreakSchedule(defaults, start);
schedule.UpdateSettings(defaults with { WorkMinutes = 10, LongEvery = 1 }, start.AddMinutes(1));
var changed = schedule.Tick(start.AddMinutes(10));
Check(changed is { Phase: BreakPhase.Resting, Kind: BreakKind.Long }, "edited settings apply to the next break");

schedule = new BreakSchedule(defaults, start);
schedule.UpdateSettings(englishSettings, start.AddMinutes(10));
Check(schedule.Tick(start.AddMinutes(10)).Remaining == TimeSpan.FromMinutes(35),
    "changing interface language preserves the active countdown");

var resetSettings = defaults with { WorkMinutes = 8, ShortMinutes = 1, LongMinutes = 2, LongEvery = 2 };
var resetSchedule = new BreakSchedule(resetSettings, start);
resetSchedule.StartNow(start);
resetSchedule.Tick(start);
now = start.AddMinutes(1);
Check(resetSchedule.Tick(now) is { BreakNumber: 1, ShortBreakNumber: 1, Kind: BreakKind.Long },
    "one completed short break advances the cadence");
now += resetSettings.WorkDuration;
Check(resetSchedule.Tick(now).Phase == BreakPhase.Resting, "the next long break is active");
now = now.AddSeconds(15);
resetSchedule.Reset(now);
Check(resetSchedule.Tick(now) is { Phase: BreakPhase.Working, Kind: BreakKind.Short, BreakNumber: 0, ShortBreakNumber: 0 } reset
    && reset.Remaining == resetSettings.WorkDuration && reset.RestDuration == resetSettings.RestDuration(BreakKind.Short),
    "reset closes the active break and starts a full work interval with a fresh cadence");

now += resetSettings.WorkDuration - TimeSpan.FromMinutes(1);
resetSchedule.Postpone(now);
Check(resetSchedule.Tick(now).Remaining == TimeSpan.FromMinutes(5), "the upcoming break is postponed");
resetSchedule.Reset(now);
Check(resetSchedule.Tick(now).Remaining == resetSettings.WorkDuration, "reset replaces the postponed deadline");
now += resetSettings.WorkDuration;
Check(resetSchedule.Tick(now) is { Phase: BreakPhase.Resting, CanPostpone: true }, "reset restores the postponement allowance");

now = now.AddSeconds(15);
resetSchedule.SetSuppressed(true, now);
Check(resetSchedule.Tick(now).Phase == BreakPhase.Deferred, "a meeting interrupts the new break");
resetSchedule.Reset(now);
resetSchedule.StartNow(now);
Check(resetSchedule.Tick(now).Remaining == resetSettings.WorkDuration, "reset keeps meeting protection active");
now = now.AddSeconds(10);
resetSchedule.SetSuppressed(false, now);
Check(resetSchedule.Tick(now).Remaining == resetSettings.WorkDuration - TimeSpan.FromSeconds(10),
    "ending the meeting keeps the new deadline");
now += resetSettings.WorkDuration - TimeSpan.FromSeconds(10);
Check(resetSchedule.Tick(now).Remaining == resetSettings.RestDuration(BreakKind.Short),
    "the next break has its full duration after the interrupted break was reset");

var reports = new MeetingReports();
var chrome = Guid.NewGuid();
var edge = Guid.NewGuid();
reports.Update(chrome, BrowserMeetingState.Meeting, start);
reports.Update(edge, BrowserMeetingState.Idle, start);
Check(reports.GetStatus(start).InMeeting, "idle browser cannot override a meeting in another browser");
Check(reports.GetStatus(start.AddSeconds(25)).ConnectionLost, "a disconnected meeting keeps protection");
reports.ClearLostMeetings(start.AddSeconds(25));
Check(!reports.GetStatus(start.AddSeconds(25)).IsProtected, "manual recovery clears only stale meetings");
reports.Update(chrome, BrowserMeetingState.Joining, start);
Check(reports.GetStatus(start).Joining, "joining can protect the screen");
Check(!reports.GetStatus(start.AddSeconds(25)).IsProtected, "a stale joining status expires");

var guide = new ExerciseGuide();
var exerciseSettings = defaults with { WorkMinutes = 1, ShortMinutes = 1, LongMinutes = 4, LongEvery = 3 };
var exerciseSchedule = new BreakSchedule(exerciseSettings, start);
now = start.AddMinutes(1);
var firstRest = exerciseSchedule.Tick(now);
Check(guide.GetCue(firstRest) is { Group: ExerciseGroup.Neck, Movement: ExerciseMovement.HeadRetraction, Position: 1, Total: 2 },
    "the first short break starts the neck block");
Check(guide.GetCue(exerciseSchedule.Tick(now.AddMilliseconds(19_999))) is { Movement: ExerciseMovement.HeadRetraction },
    "the first movement lasts a full twenty seconds");
Check(guide.GetCue(exerciseSchedule.Tick(now.AddSeconds(20))) is
    { Group: ExerciseGroup.Neck, Movement: ExerciseMovement.HeadTurn, Position: 2, ElapsedSeconds: 0 },
    "the short break advances within the same block after twenty seconds");
Check(guide.GetCue(exerciseSchedule.Tick(now.AddSeconds(45))) is
    { Group: ExerciseGroup.Neck, Movement: ExerciseMovement.HeadRetraction, Position: 1, ElapsedSeconds: 5 },
    "the short break repeats the same block after all of its movements");

now = now.AddMinutes(2);
Check(guide.GetCue(exerciseSchedule.Tick(now.AddMinutes(-1))) is null, "exercises stop when the break ends");
Check(guide.GetCue(exerciseSchedule.Tick(now)) is { Group: ExerciseGroup.Back, Movement: ExerciseMovement.SeatedBackRound, Total: 3 },
    "the next short break starts a new block");
Check(guide.GetCue(exerciseSchedule.Tick(now.AddSeconds(20))) is
    { Group: ExerciseGroup.Back, Movement: ExerciseMovement.SeatedSideBend, Position: 2 },
    "the back block advances to its second movement");
Check(guide.GetCue(exerciseSchedule.Tick(now.AddSeconds(40))) is
    { Group: ExerciseGroup.Back, Movement: ExerciseMovement.ShoulderBladeSqueeze, Position: 3 },
    "the back block advances to its third movement");

now = now.AddMinutes(2);
exerciseSchedule.Tick(now.AddMinutes(-1));
var longRest = exerciseSchedule.Tick(now);
Check(guide.GetCue(longRest) is
    { Group: ExerciseGroup.Neck, Movement: ExerciseMovement.HeadRetraction, Position: 1, Total: 11 },
    "a long break starts the full routine with the neck block");
var duringHeadTurn = exerciseSchedule.Tick(now.AddSeconds(25));
Check(guide.GetCue(duringHeadTurn) is
    { Group: ExerciseGroup.Neck, Movement: ExerciseMovement.HeadTurn, Position: 2, ElapsedSeconds: 5 },
    "the long break shows the second neck movement before switching blocks");
exerciseSchedule.SetSuppressed(true, now.AddSeconds(25));
Check(guide.GetCue(exerciseSchedule.Tick(now.AddSeconds(30))) is null, "a meeting hides exercises");
exerciseSchedule.SetSuppressed(false, now.AddMinutes(8));
now = now.AddMinutes(9);
var resumed = exerciseSchedule.Tick(now);
Check(guide.GetCue(resumed) == guide.GetCue(duringHeadTurn), "the routine resumes from the same point after a meeting");
(ExerciseGroup Group, ExerciseMovement Movement)[] remainingExercises =
[
    (ExerciseGroup.Back, ExerciseMovement.SeatedBackRound),
    (ExerciseGroup.Back, ExerciseMovement.SeatedSideBend),
    (ExerciseGroup.Back, ExerciseMovement.ShoulderBladeSqueeze),
    (ExerciseGroup.Eyes, ExerciseMovement.LookIntoDistance),
    (ExerciseGroup.Eyes, ExerciseMovement.SlowBlink),
    (ExerciseGroup.Legs, ExerciseMovement.HeelRaise),
    (ExerciseGroup.Legs, ExerciseMovement.KneeExtension),
    (ExerciseGroup.Meditation, ExerciseMovement.MindfulBreathing),
    (ExerciseGroup.Meditation, ExerciseMovement.SeatedAwareness)
];
for (int index = 0; index < remainingExercises.Length; index++)
{
    var status = exerciseSchedule.Tick(now.AddSeconds(15 + index * 20));
    var (group, movement) = remainingExercises[index];
    Check(guide.GetCue(status) is { ElapsedSeconds: 0 } cue
        && cue.Group == group && cue.Movement == movement && cue.Position == index + 3,
        $"the long break advances to {movement} in the {group} block");
}
Check(guide.GetCue(exerciseSchedule.Tick(now.AddSeconds(195))) is
    { Group: ExerciseGroup.Neck, Movement: ExerciseMovement.HeadRetraction, Position: 1, ElapsedSeconds: 0 },
    "the long routine restarts at the neck block after the last meditation cue");
exerciseSchedule.Tick(now.AddSeconds(215));
Check(guide.GetCue(exerciseSchedule.Tick(now.AddSeconds(275))) is
    { Group: ExerciseGroup.Eyes, Movement: ExerciseMovement.LookIntoDistance, Position: 1 },
    "short blocks keep rotating across a long break");
Check(guide.GetCue(exerciseSchedule.Tick(now.AddSeconds(295))) is
    { Group: ExerciseGroup.Eyes, Movement: ExerciseMovement.SlowBlink, Position: 2 },
    "the eyes block advances to its second movement");

var secondCue = firstRest with { Remaining = firstRest.RestDuration - TimeSpan.FromSeconds(20) };
Check(guide.GetCue(secondCue with { ShortBreakNumber = 3 }) is
    { Group: ExerciseGroup.Legs, Movement: ExerciseMovement.KneeExtension, Position: 2, Total: 2 },
    "the legs block has a second movement");
Check(guide.GetCue(secondCue with { ShortBreakNumber = 4 }) is
    { Group: ExerciseGroup.Meditation, Movement: ExerciseMovement.SeatedAwareness, Position: 2, Total: 2 },
    "the meditation block has a second cue");
Check(guide.GetCue(firstRest with { ShortBreakNumber = 5 }) is
    { Group: ExerciseGroup.Neck, Movement: ExerciseMovement.HeadRetraction },
    "block rotation wraps after the fifth short break");

var hiddenSchedule = new BreakSchedule(exerciseSettings, start);
var shown = hiddenSchedule.Tick(start.AddMinutes(1));
guide = new ExerciseGuide();
guide.Hide(shown.BreakNumber);
var hidden = hiddenSchedule.Tick(start.AddMinutes(1).AddSeconds(3));
Check(hidden.Remaining == TimeSpan.FromSeconds(57) && guide.GetCue(hidden) is null,
    "hiding an exercise leaves the countdown running");
hiddenSchedule.SetSuppressed(true, start.AddMinutes(1).AddSeconds(4));
hiddenSchedule.SetSuppressed(false, start.AddMinutes(10));
Check(guide.GetCue(hiddenSchedule.Tick(start.AddMinutes(11))) is null,
    "the hidden exercise stays hidden when the same break resumes");
hiddenSchedule.Tick(start.AddMinutes(12));
var nextRest = hiddenSchedule.Tick(start.AddMinutes(13));
Check(guide.GetCue(nextRest) is { Group: ExerciseGroup.Back },
    "the next break has its own visibility");
guide.Hide(nextRest.BreakNumber);
hiddenSchedule.Reset(start.AddMinutes(13));
guide.Reset();
Check(guide.GetCue(hiddenSchedule.Tick(start.AddMinutes(14))) is { Group: ExerciseGroup.Neck, Position: 1 },
    "reset restores exercise visibility and restarts the exercise rotation");

var manualLong = new BreakSchedule(defaults, start);
manualLong.StartNow(start, BreakKind.Long);
var manualRest = manualLong.Tick(start);
Check(manualRest is { Phase: BreakPhase.Resting, Kind: BreakKind.Long }
      && manualRest.Remaining == defaults.RestDuration(BreakKind.Long),
    "a requested long break starts immediately with the configured long duration");

Console.WriteLine("SmartBreak schedule, meeting and exercise checks passed.");

static void Check(bool success, string scenario)
{
    if (!success) throw new InvalidOperationException(scenario);
}
