using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using SmartBreak.Core;
using static SmartBreak.App.AppText;
using Forms = System.Windows.Forms;

namespace SmartBreak.App;

internal sealed class SmartBreakApplication : Application
{
    private static readonly Color ReadyAccent = Color.FromArgb(123, 239, 181);
    private static readonly Color PauseAccent = Color.FromArgb(246, 194, 117);
    private static readonly Color RestAccent = Color.FromArgb(186, 178, 252);
    private readonly CancellationTokenSource stop = new();
    private readonly MeetingReports reports = new();
    private readonly ExerciseGuide exercises = new();
    private readonly TickTickIntegration tickTick = new();
    private readonly long clockStart = Stopwatch.GetTimestamp();
    private readonly DateTimeOffset clockOffset = DateTimeOffset.UtcNow;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly bool openSettingsOnStart;
    private readonly Forms.ToolStripMenuItem statusItem = new() { Enabled = false };
    private readonly Forms.ToolStripMenuItem connectionItem = new() { Enabled = false };
    private readonly Forms.ToolStripMenuItem postponeItem = new();
    private readonly Forms.ToolStripMenuItem breakNowItem = new();
    private readonly Forms.ToolStripMenuItem resetItem = new();
    private readonly Forms.ToolStripMenuItem meetingItem = new();
    private readonly Forms.ToolStripMenuItem pauseItem = new();
    private readonly Forms.ToolStripMenuItem settingsItem = new();
    private readonly Forms.ToolStripMenuItem aboutItem = new();
    private readonly Forms.ToolStripMenuItem exitItem = new();
    private readonly BreakSchedule schedule;
    private readonly Dictionary<string, BreakWindow> breakWindows = new(StringComparer.OrdinalIgnoreCase);
    private BreakSettings settings;
    private BreakDisplay[] displays = [];
    private string? cursorDisplay;
    private Forms.NotifyIcon? tray;
    private Icon? readyIcon;
    private Icon? pauseIcon;
    private Icon? restIcon;
    private Icon? countdownIcon;
    private int? countdownMinutes;
    private bool countdownResting;
    private SettingsWindow? settingsWindow;
    private AboutWindow? aboutWindow;
    private bool manualMeeting;
    private bool paused;
    private bool locked;
    private bool suspended;
    private bool warned;
    private long completedBreaks;

    internal SmartBreakApplication(bool openSettingsOnStart)
    {
        this.openSettingsOnStart = openSettingsOnStart;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("Theme.xaml", UriKind.Relative) });
        settings = SettingsStore.Load();
        AppText.Apply(Resources, settings.Language);
        schedule = new BreakSchedule(settings, Now);
    }

    private DateTimeOffset Now => clockOffset + Stopwatch.GetElapsedTime(clockStart);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        displays = BreakDisplay.Read();
        CreateTray();
        tickTick.Changed += UpdateTickTick;
        tickTick.Start();

        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        _ = Task.Run(ListenForBrowser);
        _ = Task.Run(() => SettingsActivation.ListenAsync(() => Dispatcher.BeginInvoke(OpenSettings), stop.Token));

        timer.Tick += (_, _) => Refresh();
        Refresh();
        timer.Start();
        if (openSettingsOnStart)
        {
            OpenSettings();
        }
    }

    private async Task ListenForBrowser()
    {
        try
        {
            await BrowserBridge.ListenAsync((source, state) =>
            {
                Dispatcher.BeginInvoke(() =>
                {
                    reports.Update(source, state, Now);
                    Refresh();
                });
            }, stop.Token);
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"SmartBreak browser listener: {error.Message}");
        }
    }

    private void CreateTray()
    {
        readyIcon = TrayArtwork.Create(ReadyAccent);
        pauseIcon = TrayArtwork.Create(PauseAccent);
        restIcon = TrayArtwork.Create(RestAccent);

        var menu = new Forms.ContextMenuStrip();
        menu.Items.AddRange([
            statusItem, connectionItem, new Forms.ToolStripSeparator(),
            postponeItem, breakNowItem, resetItem,
            meetingItem, pauseItem, new Forms.ToolStripSeparator(), settingsItem, aboutItem, exitItem
        ]);
        UpdateTrayLanguage();
        resetItem.Click += (_, _) => ResetBreaks();
        settingsItem.Click += (_, _) => OpenSettings();
        aboutItem.Click += (_, _) => OpenAbout();
        exitItem.Click += (_, _) => Shutdown();
        postponeItem.Click += (_, _) => Postpone();
        breakNowItem.Click += (_, _) =>
        {
            schedule.StartNow(Now);
            Refresh();
        };
        meetingItem.Click += (_, _) => ToggleManualMeeting();
        pauseItem.Click += (_, _) =>
        {
            paused = !paused;
            Refresh();
        };

        tray = new Forms.NotifyIcon { Icon = readyIcon, Text = "SmartBreak", ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                OpenSettings();
            }
        };
        tray.BalloonTipClicked += (_, _) => OpenSettings();
    }

    private void UpdateTrayLanguage()
    {
        postponeItem.Text = Text("PostponeFiveMinutes");
        breakNowItem.Text = Text("BreakNow");
        resetItem.Text = Text("ResetAllBreaks");
        settingsItem.Text = Text("Settings");
        aboutItem.Text = Text("About");
        exitItem.Text = Text("Exit");
    }

    private void ToggleManualMeeting()
    {
        if (reports.GetStatus(Now).ConnectionLost)
        {
            reports.ClearLostMeetings(Now);
            manualMeeting = false;
        }
        else
        {
            manualMeeting = !manualMeeting;
        }
        Refresh();
    }

    private void Refresh()
    {
        var now = Now;
        var browser = reports.GetStatus(now);
        bool protectedMode = browser.IsProtected || manualMeeting || paused || locked || suspended;
        schedule.SetSuppressed(protectedMode, now);
        var status = schedule.Tick(now);

        bool resting = status.Phase == BreakPhase.Resting;
        string kind = Text(status.Kind == BreakKind.Long ? "LongBreak" : "ShortBreak");
        string remaining = FormatRemaining(status.Remaining);
        string? pausedReason = manualMeeting || browser.InMeeting ? Text("OnCall")
            : browser.ConnectionLost ? Text("TalkConnectionLost")
            : browser.Joining ? Text("JoiningTalk")
            : paused ? Text("Paused")
            : locked || suspended ? Text("ComputerUnavailable")
            : null;
        string title = pausedReason ?? (resting ? kind : Text("NextBreak"));
        string connection = Text(browser.ConnectionLost ? "BrowserConnectionLost"
            : browser.Connected ? "BrowserConnected" : "BrowserDisconnected");

        statusItem.Text = pausedReason ?? $"{title} · {remaining}";
        connectionItem.Text = connection;
        postponeItem.Visible = status.CanPostpone;
        breakNowItem.Enabled = !protectedMode && !resting;
        pauseItem.Text = Text(paused ? "ResumeTimer" : "Pause");
        meetingItem.Text = Text(manualMeeting || browser.ConnectionLost ? "EndCallPause" : "OnCall");
        UpdateTray(protectedMode, resting, status.Remaining);

        settingsWindow?.UpdateStatus(title, remaining, kind, connection, browser.Connected, protectedMode,
            breakNowItem.Enabled, resting && pausedReason is null);

        if (resting)
        {
            UpdateBreakWindows(status, kind, remaining);
        }
        else
        {
            CloseBreak();
        }

        if (status.BreakNumber > completedBreaks)
        {
            completedBreaks = status.BreakNumber;
            SystemSounds.Asterisk.Play();
        }

        bool warn = !protectedMode && status.Phase == BreakPhase.Warning;
        if (warn && !warned)
        {
            tray?.ShowBalloonTip(7000, FormatText("BreakInOneMinute", kind),
                Text(status.CanPostpone ? "PostponeAvailable" : "GetReadyToRest"),
                Forms.ToolTipIcon.None);
        }
        warned = warn;
    }

    private void UpdateTray(bool protectedMode, bool resting, TimeSpan remaining)
    {
        if (tray is null)
        {
            return;
        }

        tray.Text = $"SmartBreak · {statusItem.Text}";
        int? minutes = settings.ShowTrayCountdown && !protectedMode
            ? (int)Math.Ceiling(remaining.TotalMinutes)
            : null;
        if (minutes is null)
        {
            var icon = protectedMode ? pauseIcon : resting ? restIcon : readyIcon;
            if (tray.Icon != icon)
            {
                tray.Icon = icon;
            }
            countdownIcon?.Dispose();
            countdownIcon = null;
            countdownMinutes = null;
        }
        else if (countdownMinutes != minutes || countdownResting != resting)
        {
            var icon = TrayArtwork.Create(resting ? RestAccent : ReadyAccent, minutes);
            tray.Icon = icon;
            countdownIcon?.Dispose();
            countdownIcon = icon;
            countdownMinutes = minutes;
            countdownResting = resting;
        }
    }

    private void UpdateBreakWindows(BreakStatus status, string kind, string remaining)
    {
        var targets = TargetDisplays();
        foreach (string id in breakWindows.Keys.Except(targets.Select(display => display.Id), StringComparer.OrdinalIgnoreCase).ToArray())
        {
            breakWindows[id].Dismiss();
            breakWindows.Remove(id);
        }

        var cue = exercises.GetCue(status);
        var tasks = tickTick.Current;
        foreach (var display in targets)
        {
            if (!breakWindows.TryGetValue(display.Id, out var window))
            {
                window = new BreakWindow(display.Bounds, activate: breakWindows.Count == 0);
                window.PostponeRequested += Postpone;
                window.MeetingRequested += () => { manualMeeting = true; Refresh(); };
                window.EmergencyRequested += () => { schedule.EmergencyExit(Now); Refresh(); };
                window.HideExercisesRequested += () =>
                {
                    exercises.Hide(status.BreakNumber);
                    Refresh();
                };
                breakWindows.Add(display.Id, window);
            }
            window.UpdateBounds(display.Bounds);
            window.UpdateStatus(status, kind, remaining, cue);
            window.UpdateTickTick(tasks);
            if (!window.IsVisible)
            {
                window.Show();
            }
        }
    }

    private void UpdateTickTick()
    {
        var view = tickTick.Current;
        settingsWindow?.UpdateTickTick(view);
        foreach (var window in breakWindows.Values)
        {
            window.UpdateTickTick(view);
        }
    }

    private BreakDisplay[] TargetDisplays()
    {
        if (cursorDisplay is null)
        {
            var bounds = Forms.Screen.FromPoint(Forms.Control.MousePosition).Bounds;
            cursorDisplay = displays.FirstOrDefault(display => display.Bounds == bounds)?.Id;
        }
        if (settings.BreakMonitor == BreakDisplay.All || displays.Length == 0)
        {
            return displays;
        }

        string? selected = settings.BreakMonitor ?? cursorDisplay;
        var target = displays.FirstOrDefault(display => string.Equals(display.Id, selected, StringComparison.OrdinalIgnoreCase));
        return [target ?? displays[0]];
    }

    private void Postpone()
    {
        schedule.Postpone(Now);
        Refresh();
    }

    private void ResetBreaks()
    {
        schedule.Reset(Now);
        exercises.Reset();
        completedBreaks = 0;
        warned = false;
        Refresh();
    }

    private void OpenSettings()
    {
        if (settingsWindow is null)
        {
            settingsWindow = new SettingsWindow(settings, displays,
                SaveSettings,
                () =>
                {
                    schedule.StartNow(Now, BreakKind.Long);
                    Refresh();
                }, tickTick);
            settingsWindow.Closed += (_, _) => settingsWindow = null;
            settingsWindow.Show();
        }
        Refresh();
        if (settingsWindow.WindowState == WindowState.Minimized)
        {
            settingsWindow.WindowState = WindowState.Normal;
        }
        settingsWindow.Activate();
    }

    private void SaveSettings(BreakSettings updated)
    {
        SettingsStore.Save(updated);
        bool languageChanged = settings.Language != updated.Language;
        settings = updated;
        schedule.UpdateSettings(updated, Now);
        if (languageChanged)
        {
            AppText.Apply(Resources, updated.Language);
            UpdateTrayLanguage();
            settingsWindow?.UpdateDisplays(displays);
            settingsWindow?.UpdateTickTick(tickTick.Current);
            aboutWindow?.UpdateLanguage();
            foreach (var window in breakWindows.Values)
            {
                window.UpdateLanguage();
            }
        }
        Refresh();
    }

    private void CloseBreak()
    {
        foreach (var window in breakWindows.Values)
        {
            window.Dismiss();
        }
        breakWindows.Clear();
        cursorDisplay = null;
    }

    private void OpenAbout()
    {
        if (aboutWindow is null)
        {
            aboutWindow = new AboutWindow();
            aboutWindow.Closed += (_, _) => aboutWindow = null;
            aboutWindow.Show();
        }
        if (aboutWindow.WindowState == WindowState.Minimized)
        {
            aboutWindow.WindowState = WindowState.Normal;
        }
        aboutWindow.Activate();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            displays = BreakDisplay.Read();
            settingsWindow?.UpdateDisplays(displays);
            Refresh();
        });
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)
        {
            Dispatcher.BeginInvoke(() =>
            {
                locked = e.Reason == SessionSwitchReason.SessionLock;
                Refresh();
            });
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode is PowerModes.Suspend or PowerModes.Resume)
        {
            Dispatcher.BeginInvoke(() =>
            {
                suspended = e.Mode == PowerModes.Suspend;
                Refresh();
            });
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        timer.Stop();
        stop.Cancel();
        tickTick.Changed -= UpdateTickTick;
        tickTick.Dispose();
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        CloseBreak();
        if (tray is not null)
        {
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
        }
        readyIcon?.Dispose();
        pauseIcon?.Dispose();
        restIcon?.Dispose();
        countdownIcon?.Dispose();
        base.OnExit(e);
    }

    private static string FormatRemaining(TimeSpan time)
    {
        var seconds = (int)Math.Ceiling(time.TotalSeconds);
        return $"{seconds / 60:00}:{seconds % 60:00}";
    }
}
