using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using SmartBreak.Core;

namespace SmartBreak.App;

public partial class BreakWindow : Window
{
    private static readonly TimeSpan ExitHoldTime = TimeSpan.FromSeconds(5);
    private readonly DispatcherTimer holdTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly Stopwatch hold = new();
    private Rectangle displayBounds;
    private TickTickView? tickTick;
    private bool canClose;

    internal event Action? PostponeRequested;
    internal event Action? MeetingRequested;
    internal event Action? EmergencyRequested;
    internal event Action? HideExercisesRequested;

    internal BreakWindow(Rectangle bounds, bool activate)
    {
        InitializeComponent();
        displayBounds = bounds;
        ShowActivated = activate;
        holdTimer.Tick += (_, _) => ReadHold();
        Deactivated += (_, _) => ResetHold();
        SourceInitialized += (_, _) => PlaceOnDisplay();
        SizeChanged += (_, _) => ArrangeTasks();
        if (activate)
        {
            Loaded += (_, _) => MeetingButton.Focus();
        }
        Closing += VerifyClose;
    }

    internal void UpdateBounds(Rectangle bounds)
    {
        if (displayBounds != bounds)
        {
            displayBounds = bounds;
            PlaceOnDisplay();
        }
    }

    private void PlaceOnDisplay()
    {
        const uint noActivate = 0x0010;
        SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), displayBounds.X, displayBounds.Y,
            displayBounds.Width, displayBounds.Height, noActivate);
    }

    internal void UpdateStatus(BreakStatus status, string kind, string remaining, ExerciseCue? cue)
    {
        KindText.Text = kind;
        CountdownText.Text = remaining;
        RestProgress.Maximum = status.RestDuration.TotalSeconds;
        RestProgress.Value = status.RestDuration.TotalSeconds - status.Remaining.TotalSeconds;
        PostponeButton.Visibility = status.CanPostpone ? Visibility.Visible : Visibility.Collapsed;
        UpdateExercise(cue);
    }

    internal void UpdateTickTick(TickTickView view)
    {
        if (ReferenceEquals(tickTick, view))
        {
            return;
        }

        if (tickTick is null || !view.Tasks.SequenceEqual(tickTick.Tasks))
        {
            TickTickList.ItemsSource = view.Tasks;
        }
        tickTick = view;
        TickTickPanel.Visibility = view.Enabled ? Visibility.Visible : Visibility.Collapsed;
        TickTickList.Visibility = view.Tasks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        TickTickNotice.Text = view.Notice ?? (view.Tasks.Count == 0 ? "Нет задач со сроком на сегодня или раньше." : "");
        TickTickNotice.Visibility = TickTickNotice.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ArrangeTasks();
    }

    private void ArrangeTasks()
    {
        bool beside = tickTick?.Enabled == true && ActualWidth >= 900;
        BreakCard.Width = beside ? 850 : 540;
        TaskGap.Width = new GridLength(beside ? 12 : 0);
        TaskColumn.Width = new GridLength(beside ? 305 : 0);
        Grid.SetRow(TickTickPanel, beside ? 0 : 1);
        Grid.SetColumn(TickTickPanel, beside ? 2 : 0);
        TickTickPanel.Margin = new Thickness(0, beside ? 0 : 12, 0, 0);
        TickTickList.MaxHeight = beside ? 190 : 110;
    }

    private void UpdateExercise(ExerciseCue? cue)
    {
        if (cue is not { } exercise)
        {
            if (HideExercisesButton.IsKeyboardFocusWithin)
            {
                MeetingButton.Focus();
            }
            ExerciseDrawing.SetCue(null);
            ExercisePanel.Visibility = Visibility.Collapsed;
            RestPrompt.Visibility = Visibility.Visible;
            return;
        }

        var (title, instruction) = exercise.Movement switch
        {
            ExerciseMovement.HeadRetraction => ("Мягко отведи голову назад",
                "Сдвинь голову немного назад. Смотри прямо, не опуская подбородок."),
            ExerciseMovement.HeadTurn => ("Поверни голову в стороны",
                "Медленно поверни голову в сторону и вернись в центр. Повтори в другую сторону."),
            ExerciseMovement.ShoulderBladeSqueeze => ("Сведи и отпусти лопатки",
                "Расслабь плечи и мягко сведи лопатки. Затем отпусти."),
            ExerciseMovement.LookIntoDistance => ("Посмотри вдаль",
                "Оторви взгляд от экрана и ненадолго задержи его на дальнем предмете, например за окном."),
            ExerciseMovement.SlowBlink => ("Мягко поморгай",
                "Несколько раз спокойно закрой и открой глаза. Держи лицо расслабленным."),
            ExerciseMovement.MindfulBreathing => ("Медитация на дыхании",
                "Устройся удобно и обрати внимание на вдох и выдох. Дыши в своём ритме. Если отвлечёшься, мягко верни внимание к дыханию."),
            ExerciseMovement.SeatedAwareness => ("Почувствуй опору",
                "Поставь стопы на пол и заметь, как они его касаются. Затем обрати внимание на опору сиденья."),
            ExerciseMovement.HeelRaise => ("Подними пятки",
                "Сядь и поставь стопы на пол. Подними пятки, оставляя носки на полу, затем плавно опусти."),
            ExerciseMovement.KneeExtension => ("Выпрями ногу сидя",
                "Мягко выпрями одну ногу в колене и опусти стопу на пол. Повтори другой ногой."),
            ExerciseMovement.SeatedBackRound => ("Слегка округли спину",
                "Сядь, поставь стопы на пол и положи ладони на бёдра. Слегка округли спину, затем вернись в ровное положение."),
            ExerciseMovement.SeatedSideBend => ("Наклонись в сторону сидя",
                "Поставь стопы на пол и слегка наклонись корпусом вбок. Вернись в центр и повтори в другую сторону."),
            _ => throw new ArgumentOutOfRangeException(nameof(cue))
        };
        ExerciseGroupText.Text = exercise.Group switch
        {
            ExerciseGroup.Neck => "Шея",
            ExerciseGroup.Back => "Спина",
            ExerciseGroup.Eyes => "Глаза",
            ExerciseGroup.Legs => "Ноги",
            ExerciseGroup.Meditation => "Медитация",
            _ => ""
        };
        ExerciseGroupText.Visibility = exercise.Group.HasValue ? Visibility.Visible : Visibility.Collapsed;
        ExerciseTitle.Text = title;
        ExerciseInstruction.Text = instruction;
        ExerciseSafety.Visibility = exercise.Movement is ExerciseMovement.LookIntoDistance or ExerciseMovement.SlowBlink
            or ExerciseMovement.MindfulBreathing or ExerciseMovement.SeatedAwareness
            ? Visibility.Collapsed : Visibility.Visible;
        ExerciseProgress.Visibility = exercise.Total > 1 ? Visibility.Visible : Visibility.Collapsed;
        ExerciseProgress.Text = $"{exercise.Position} из {exercise.Total}";
        RestPrompt.Visibility = Visibility.Collapsed;
        ExercisePanel.Visibility = Visibility.Visible;
        ExerciseDrawing.SetCue(exercise);
    }

    internal void Dismiss()
    {
        canClose = true;
        ResetHold();
        Close();
    }

    private void VerifyClose(object? sender, CancelEventArgs e) => e.Cancel = !canClose;
    private void PostponeClick(object sender, RoutedEventArgs e) => PostponeRequested?.Invoke();
    private void MeetingClick(object sender, RoutedEventArgs e) => MeetingRequested?.Invoke();
    private void HideExercisesClick(object sender, RoutedEventArgs e) => HideExercisesRequested?.Invoke();

    private void StartMouseHold(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        EmergencyButton.Focus();
        if (EmergencyButton.CaptureMouse())
        {
            StartHold();
        }
    }

    private void EndMouseHold(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ResetHold();
    }

    private void StartKeyHold(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter)
        {
            e.Handled = true;
            if (!e.IsRepeat)
            {
                StartHold();
            }
        }
    }

    private void EndKeyHold(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter)
        {
            e.Handled = true;
            ResetHold();
        }
    }

    private void CancelHold(object sender, RoutedEventArgs e) => ResetHold();

    private void StartHold()
    {
        hold.Restart();
        ReadHold();
        holdTimer.Start();
    }

    private void ReadHold()
    {
        var left = ExitHoldTime - hold.Elapsed;
        if (left <= TimeSpan.Zero)
        {
            ResetHold();
            EmergencyRequested?.Invoke();
        }
        else
        {
            EmergencyButton.Content = $"Продолжай удерживать · {Math.Ceiling(left.TotalSeconds):0} с";
        }
    }

    private void ResetHold()
    {
        holdTimer.Stop();
        hold.Reset();
        EmergencyButton.Content = "Удерживай 5 секунд для выхода";
        if (EmergencyButton.IsMouseCaptured)
        {
            EmergencyButton.ReleaseMouseCapture();
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
