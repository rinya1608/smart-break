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
        UpdateDisplays(displays);
        UpdateTickTick(tickTick.Current);
        Closed += (_, _) => tickTickSignIn?.Cancel();

        WorkInput.TextChanged += (_, _) => SettingsChanged();
        ShortInput.TextChanged += (_, _) => SettingsChanged();
        LongInput.TextChanged += (_, _) => SettingsChanged();
        EveryInput.TextChanged += (_, _) => SettingsChanged();
        TrayCountdownInput.Checked += (_, _) => SettingsChanged();
        TrayCountdownInput.Unchecked += (_, _) => SettingsChanged();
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
            Message("Не удалось прочитать настройку автозапуска.", "ErrorBrush");
        }
    }

    internal void UpdateDisplays(IReadOnlyList<BreakDisplay> displays)
    {
        string? selected = MonitorInput.SelectedItem is ComboBoxItem item ? item.Tag as string : savedSettings.BreakMonitor;
        MonitorInput.SelectionChanged -= MonitorChanged;
        MonitorInput.Items.Clear();
        MonitorInput.Items.Add(new ComboBoxItem { Content = "Монитор под курсором" });
        MonitorInput.Items.Add(new ComboBoxItem { Content = "Все мониторы", Tag = BreakDisplay.All });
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
            var unavailable = new ComboBoxItem { Content = "Выбранный монитор (отключён)", Tag = selected };
            MonitorInput.Items.Add(unavailable);
            MonitorInput.SelectedItem = unavailable;
        }
        MonitorInput.SelectionChanged += MonitorChanged;
    }

    internal void UpdateStatus(string title, string remaining, string kind, string connection, bool browserConnected,
        bool protectedMode, bool canStartBreak)
    {
        StatusText.Text = title;
        TimeText.Text = protectedMode ? "—" : remaining;
        NextBreakText.Text = title == kind ? "Идёт перерыв" : kind;
        ConnectionText.Text = connection;
        ConnectTalkButton.Visibility = browserConnected ? Visibility.Collapsed : Visibility.Visible;
        LongBreakNowButton.IsEnabled = canStartBreak;
    }

    internal void UpdateTickTick(TickTickView view)
    {
        bool signingIn = tickTickSignIn is not null;
        TickTickStatus.Text = signingIn ? "Подтверди доступ в браузере."
            : view.Notice ?? (view.Enabled ? "TickTick подключён." : "TickTick не подключён.");
        TickTickStatus.Foreground = (Brush)FindResource("MutedBrush");
        SignInTickTickButton.Content = signingIn ? "Отменить вход" : "Войти в TickTick";
        SignInTickTickButton.Visibility = signingIn || !view.Enabled || view.RequiresSignIn
            ? Visibility.Visible : Visibility.Collapsed;
        SignInTickTickButton.IsEnabled = tickTickSignIn?.IsCancellationRequested != true;
        TickTickTokenOptions.IsEnabled = !signingIn;
        ConnectTickTickButton.Content = view.Enabled ? "Заменить токен" : "Подключить по токену";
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
            TickTickError("Не удалось открыть браузер. Открой ticktick.com/webapp вручную.");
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
        string? failure = null;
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
            failure = "Время входа истекло. Попробуй ещё раз.";
        }
        catch (Exception error) when (error is HttpRequestException or IOException or SocketException or JsonException or OperationCanceledException)
        {
            failure = "Не удалось завершить вход в TickTick. Попробуй ещё раз.";
        }
        catch (Win32Exception)
        {
            failure = "Windows не удалось открыть браузер или сохранить доступ.";
        }
        finally
        {
            tickTickSignIn = null;
            UpdateTickTick(tickTick.Current);
        }

        if (failure is not null)
        {
            TickTickError(failure);
        }
        else if (canceled)
        {
            TickTickStatus.Text = "Вход отменён.";
        }
    }

    private void ConnectTickTickClick(object sender, RoutedEventArgs e)
    {
        string token = TickTickToken.Password.Trim();
        if (token.Length == 0 || token.Any(character => character <= ' ' || character >= '\u007f'))
        {
            TickTickError("Вставь личный API-токен из настроек TickTick.");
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
            TickTickError("Windows не удалось сохранить токен TickTick.");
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
            TickTickError("Windows не удалось удалить токен TickTick.");
        }
    }

    private void TickTickError(string text)
    {
        TickTickStatus.Text = text;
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
            Message("Введите целые числа во все поля.", "ErrorBrush");
            return;
        }
        if (updated == savedSettings)
        {
            return;
        }
        if (!updated.IsValid)
        {
            ScheduleTab.IsSelected = true;
            Message("Работа — 1–240 мин, перерывы — 1–120 мин, частота — 1–24.", "ErrorBrush");
            return;
        }

        try
        {
            save(updated);
            savedSettings = updated;
            SaveButton.Visibility = Visibility.Collapsed;
            Message("Настройки сохранены", "AccentBrush");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Message("Не удалось сохранить настройки.", "ErrorBrush");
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

        return new BreakSettings
        {
            WorkMinutes = work,
            ShortMinutes = shortRest,
            LongMinutes = longRest,
            LongEvery = every,
            BreakMonitor = (MonitorInput.SelectedItem as ComboBoxItem)?.Tag as string,
            ShowTrayCountdown = TrayCountdownInput.IsChecked == true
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
            Message(enable ? "Автозапуск включён." : "Автозапуск выключен.", "AccentBrush");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
        {
            StartupInput.IsChecked = startupEnabled;
            Message(error is InvalidOperationException ? error.Message : "Не удалось изменить настройку автозапуска.", "ErrorBrush");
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
            Message("Связь настроена. Загрузи или перезагрузи расширение в браузере.", "AccentBrush");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            Message("Windows не разрешила зарегистрировать связь с браузером.", "ErrorBrush");
        }
        catch (InvalidOperationException error)
        {
            Message(error.Message, "ErrorBrush");
        }
    }
}
