namespace SmartBreak.Core;

public enum ExerciseMovement
{
    HeadRetraction,
    HeadTurn,
    ShoulderBladeSqueeze,
    LookIntoDistance,
    SlowBlink,
    MindfulBreathing,
    HeelRaise,
    KneeExtension,
    SeatedBackRound,
    SeatedSideBend,
    SeatedAwareness
}

public enum ExerciseGroup { Neck, Back, Eyes, Legs, Meditation }

public readonly record struct ExerciseCue(
    ExerciseMovement Movement, double ElapsedSeconds, int Position, int Total, ExerciseGroup? Group = null);

public sealed class ExerciseGuide
{
    public const int SecondsPerMovement = 20;

    private static readonly (ExerciseGroup Group, ExerciseMovement Movement)[][] Blocks =
    [
        CreateBlock(ExerciseGroup.Neck, ExerciseMovement.HeadRetraction, ExerciseMovement.HeadTurn),
        CreateBlock(ExerciseGroup.Back, ExerciseMovement.SeatedBackRound, ExerciseMovement.SeatedSideBend,
            ExerciseMovement.ShoulderBladeSqueeze),
        CreateBlock(ExerciseGroup.Eyes, ExerciseMovement.LookIntoDistance, ExerciseMovement.SlowBlink),
        CreateBlock(ExerciseGroup.Legs, ExerciseMovement.HeelRaise, ExerciseMovement.KneeExtension),
        CreateBlock(ExerciseGroup.Meditation, ExerciseMovement.MindfulBreathing, ExerciseMovement.SeatedAwareness)
    ];

    private static readonly (ExerciseGroup Group, ExerciseMovement Movement)[] LongRoutine =
        Blocks.SelectMany(block => block).ToArray();

    private long? hiddenBreak;

    public void Hide(long breakNumber) => hiddenBreak = breakNumber;

    public void Reset() => hiddenBreak = null;

    public ExerciseCue? GetCue(BreakStatus status)
    {
        if (status.Phase != BreakPhase.Resting || hiddenBreak == status.BreakNumber)
        {
            return null;
        }

        var elapsed = (status.RestDuration - status.Remaining).TotalSeconds;
        if (elapsed < 0)
        {
            return null;
        }

        var routine = status.Kind == BreakKind.Long
            ? LongRoutine
            : Blocks[(int)(status.ShortBreakNumber % Blocks.Length)];
        double cycleElapsed = elapsed % (routine.Length * SecondsPerMovement);
        int position = (int)(cycleElapsed / SecondsPerMovement);
        var (group, movement) = routine[position];
        return new(movement, cycleElapsed - position * SecondsPerMovement, position + 1, routine.Length, group);
    }

    private static (ExerciseGroup Group, ExerciseMovement Movement)[] CreateBlock(
        ExerciseGroup group, params ExerciseMovement[] movements) =>
        movements.Select(movement => (group, movement)).ToArray();
}
