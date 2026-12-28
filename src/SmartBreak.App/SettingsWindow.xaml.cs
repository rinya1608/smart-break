using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Security;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Navigation;
using SmartBreak.Core;
using static SmartBreak.App.AppText;

namespace SmartBreak.App;

public partial class SettingsWindow : Window
{
    private readonly Action<BreakSettings> save;
    private readonly Action startLongBreak;
    private readonly TickTickIntegration tickTick;
    private CancellationTokenSource? tickTickSignIn;
    private BreakSettings savedSettings;
    private bool startupEnabled;

    internal SettingsWindow(BreakSettings settings, IReadOnlyList<BreakDisplay> displays,
        Action<BreakSettings> save, Action startLongBreak, TickTickIntegration tickTick)
    {
        InitializeComponent();
        this.save = save;
        this.startLongBreak = startLongBreak;
        this.tickTick = tickTick;
        savedSettings = settings;
        WorkInput.Text = settings.WorkMinutes.ToString();
        ShortInput.Text = settings.ShortMinutes.ToString();
        LongInput.Text = settings.LongMinutes.ToString();
        EveryInput.Text = settings.LongEvery.ToString();
        TrayCountdownInput.IsChecked = settings.ShowTrayCountdown;
        LanguageInput.SelectedValue = settings.Language;
        UpdateDisplays(displays);
        UpdateTickTick(tickTick.Current);
        Closed += (_, _) => tickTickSignIn?.Cancel();

        WorkInput.TextChanged += (_, _) => SettingsChanged();
        ShortInput.TextChanged += (_, _) => SettingsChanged();
        LongInput.TextChanged += (_, _) => SettingsChanged();
        EveryInput.TextChanged += (_, _) => SettingsChanged();
        TrayCountdownInput.Checked += (_, _) => SettingsChanged();
        TrayCountdownInput.Unchecked += (_, _) => SettingsChanged();
        LanguageInput.SelectionChanged += (_, _) => SettingsChanged();
        StartupInput.Checked += StartupChanged;
        StartupInput.Unchecked += StartupChanged;
        try
        {
            startupEnabled = StartupRegistration.IsEnabled();
            StartupInput.IsChecked = startupEnabled;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            StartupInput.IsEnabled = false;
            Message(Text("StartupReadFailed"), "ErrorBrush");
        }
    }

    internal void UpdateDisplays(IReadOnlyList<BreakDisplay> displays)
    {
        string? selected = MonitorInput.SelectedItem is ComboBoxItem item ? item.Tag as string : savedSettings.BreakMonitor;
        MonitorInput.SelectionChanged -= MonitorChanged;
        MonitorInput.Items.Clear();
        MonitorInput.Items.Add(new ComboBoxItem { Content = Text("CursorMonitor") });
        MonitorInput.Items.Add(new ComboBoxItem { Content = Text("AllMonitors"), Tag = BreakDisplay.All });
        foreach (var display in displays)
        {
            MonitorInput.Items.Add(new ComboBoxItem { Content = display.Label, Tag = display.Id });
        }

        foreach (ComboBoxItem option in MonitorInput.Items)
        {
            if (string.Equals(option.Tag as string, selected, StringComparison.OrdinalIgnoreCase))
            {
                MonitorInput.SelectedItem = option;
                break;
            }
        }
        if (MonitorInput.SelectedItem is null)
        {
            var unavailable = new ComboBoxItem { Content = Text("UnavailableMonitor"), Tag = selected };
            MonitorInput.Items.Add(unavailable);
            MonitorInput.SelectedItem = unavailable;
        }
        MonitorInput.SelectionChanged += MonitorChanged;
    }

    internal void UpdateStatus(string title, string remaining, string kind, string connection, bool browserConnected,
        bool protectedMode, bool canStartBreak, bool breakInProgress)
    {
        StatusText.Text = title;
        TimeText.Text = protectedMode ? "—" : remaining;
        NextBreakText.Text = breakInProgress ? Text("BreakInProgress") : kind;
        ConnectionText.Text = connection;
        ConnectTalkButton.Visibility = browserConnected ? Visibility.Collapsed : Visibility.Visible;
        LongBreakNowButton.IsEnabled = canStartBreak;
    }

    internal void UpdateTickTick(TickTickView view)
    {
        bool signingIn = tickTickSignIn is not null;
        TickTickStatus.Text = Text(signingIn ? "TickTickConfirmBrowser"
            : view.NoticeKey ?? (view.Enabled ? "TickTickConnected" : "TickTickDisconnected"));
        TickTickStatus.Foreground = (Brush)FindResource("MutedBrush");
        SignInTickTickButton.Content = Text(signingIn ? "TickTickCancelSignIn" : "TickTickSignIn");
        SignInTickTickButton.Visibility = signingIn || !view.Enabled || view.RequiresSignIn
            ? Visibility.Visible : Visibility.Collapsed;
        SignInTickTickButton.IsEnabled = tickTickSignIn?.IsCancellationRequested != true;
        TickTickTokenOptions.IsEnabled = !signingIn;
        ConnectTickTickButton.Content = Text(view.Enabled ? "TickTickReplaceToken" : "TickTickConnectToken");
        DisconnectTickTickButton.IsEnabled = !signingIn;
        DisconnectTickTickButton.Visibility = view.Enabled ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenTickTick(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        try
        {
            OpenInBrowser(e.Uri);
        }
        catch (Win32Exception)
        {
            TickTickError("TickTickOpenBrowserFailed");
        }
    }

    private static void OpenInBrowser(Uri uri)
    {
        using var browser = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    private async void SignInTickTickClick(object sender, RoutedEventArgs e)
    {
        if (tickTickSignIn is not null)
        {
            tickTickSignIn.Cancel();
            SignInTickTickButton.IsEnabled = false;
            return;
        }

        using var attempt = new CancellationTokenSource();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(attempt.Token, timeout.Token);
        tickTickSignIn = attempt;
        UpdateTickTick(tickTick.Current);
        string? failureKey = null;
        bool canceled = false;
        try
        {
            if (await tickTick.SignInAsync(OpenInBrowser, cancellation.Token))
            {
                TickTickToken.Clear();
            }
            else
            {
                canceled = true;
            }
        }
        catch (OperationCanceledException) when (attempt.IsCancellationRequested)
        {
            canceled = true;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            failureKey = "TickTickSignInExpired";
        }
        catch (Exception error) when (error is HttpRequestException or IOException or SocketException or JsonException or OperationCanceledException)
        {
            failureKey = "TickTickSignInFailed";
        }
        catch (Win32Exception)
        {
            failureKey = "TickTickBrowserOrSaveFailed";
        }
        finally
        {
            tickTickSignIn = null;
            UpdateTickTick(tickTick.Current);
        }

        if (failureKey is not null)
        {
            TickTickError(failureKey);
        }
        else if (canceled)
        {
            TickTickStatus.Text = Text("TickTickSignInCanceled");
        }
    }

    private void ConnectTickTickClick(object sender, RoutedEventArgs e)
    {
        string token = TickTickToken.Password.Trim();
        if (token.Length == 0 || token.Any(character => character <= ' ' || character >= '\u007f'))
        {
            TickTickError("TickTickTokenRequired");
            TickTickToken.Focus();
            return;
        }

        try
        {
            tickTick.Connect(token);
            TickTickToken.Clear();
        }
        catch (Win32Exception)
        {
            TickTickError("TickTickTokenSaveFailed");
        }
    }

    private void DisconnectTickTickClick(object sender, RoutedEventArgs e)
    {
        try
        {
            tickTick.Disconnect();
            TickTickToken.Clear();
        }
        catch (Win32Exception)
        {
            TickTickError("TickTickTokenDeleteFailed");
        }
    }

    private void TickTickError(string key)
    {
        TickTickStatus.Text = Text(key);
        TickTickStatus.Foreground = (Brush)FindResource("ErrorBrush");
    }

    private void LongBreakNowClick(object sender, RoutedEventArgs e) => startLongBreak();

    private void MonitorChanged(object sender, SelectionChangedEventArgs e) => SettingsChanged();

    private void SettingsChanged()
    {
        SaveButton.Visibility = ReadSettings() == savedSettings ? Visibility.Collapsed : Visibility.Visible;
        SaveMessage.Text = string.Empty;
    }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        var updated = ReadSettings();
        if (updated is null)
        {
            ScheduleTab.IsSelected = true;
            Message(Text("ScheduleNumbersRequired"), "ErrorBrush");
            return;
        }
        if (updated == savedSettings)
        {
            return;
        }
        if (!updated.IsValid)
        {
            ScheduleTab.IsSelected = true;
            Message(Text("ScheduleRanges"), "ErrorBrush");
            return;
        }

        try
        {
            save(updated);
            savedSettings = updated;
            SaveButton.Visibility = Visibility.Collapsed;
            Message(Text("SettingsSaved"), "AccentBrush");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Message(Text("SettingsSaveFailed"), "ErrorBrush");
        }
    }

    private BreakSettings? ReadSettings()
    {
        if (!int.TryParse(WorkInput.Text, out int work) ||
            !int.TryParse(ShortInput.Text, out int shortRest) ||
            !int.TryParse(LongInput.Text, out int longRest) ||
            !int.TryParse(EveryInput.Text, out int every))
        {
            return null;
        }

        return savedSettings with
        {
            WorkMinutes = work,
            ShortMinutes = shortRest,
            LongMinutes = longRest,
            LongEvery = every,
            BreakMonitor = (MonitorInput.SelectedItem as ComboBoxItem)?.Tag as string,
            ShowTrayCountdown = TrayCountdownInput.IsChecked == true,
            Language = NormalizeLanguage(LanguageInput.SelectedValue as string)
        };
    }

    private void StartupChanged(object sender, RoutedEventArgs e)
    {
        bool enable = StartupInput.IsChecked == true;
        if (enable == startupEnabled)
        {
            return;
        }

        try
        {
            StartupRegistration.SetEnabled(enable);
            startupEnabled = enable;
            Message(Text(enable ? "StartupEnabled" : "StartupDisabled"), "AccentBrush");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
        {
            StartupInput.IsChecked = startupEnabled;
            Message(error is InvalidOperationException ? error.Message : Text("StartupUpdateFailed"), "ErrorBrush");
        }
    }

    private void Message(string text, string brush)
    {
        SaveMessage.Text = text;
        SaveMessage.Foreground = (Brush)FindResource(brush);
    }

    private void ConnectClick(object sender, RoutedEventArgs e)
    {
        try
        {
            BrowserRegistration.Register();
            Message(Text("TalkRegistered"), "AccentBrush");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            Message(Text("TalkRegistrationDenied"), "ErrorBrush");
        }
        catch (InvalidOperationException error)
        {
            Message(error.Message, "ErrorBrush");
        }
    }
}
