using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SmartBreak.App;

internal sealed record TickTickBreakTask(string Title, DateOnly DueDay, bool Overdue)
{
    public string DueLabel => Overdue ? $"Просрочено · {DueDay:dd.MM}" : "Сегодня";
}

internal sealed record TickTickView(bool Enabled, string? Notice, IReadOnlyList<TickTickBreakTask> Tasks, bool RequiresSignIn);

internal sealed class TickTickIntegration : IDisposable
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(3);
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        BaseAddress = new Uri("https://api.ticktick.com/open/v1/"),
        Timeout = TimeSpan.FromSeconds(10)
    };
    private readonly TickTickClient client;
    private readonly TickTickOAuth oauth;
    private CancellationTokenSource? refresh;
    private TickTickResult? result;
    private DateOnly? viewDate;
    private TickTickView? view;
    private bool enabled;
    private bool requiresSignIn;
    private string? notice;

    internal TickTickIntegration()
    {
        client = new TickTickClient(http);
        oauth = new TickTickOAuth(http);
    }

    internal event Action? Changed;

    internal TickTickView Current
    {
        get
        {
            var today = result is null ? (DateOnly?)null
                : DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, result.TimeZone).DateTime);
            if (view is null || viewDate != today)
            {
                viewDate = today;
                var tasks = result is not null && today is { } date ? SelectTasks(result, date) : [];
                view = new TickTickView(enabled, notice, tasks, requiresSignIn);
            }
            return view;
        }
    }

    internal void Start()
    {
        try
        {
            if (TickTickCredentials.Read() is { Length: > 0 } token)
            {
                SetToken(token);
            }
        }
        catch (Win32Exception)
        {
            SetNotice("Не удалось прочитать токен из хранилища Windows.");
        }
    }

    internal void Connect(string token)
    {
        TickTickCredentials.Write(token);
        SetToken(token);
    }

    internal async Task<bool> SignInAsync(Action<Uri> openBrowser, CancellationToken cancellation)
    {
        var token = await oauth.SignInAsync(openBrowser, cancellation);
        if (token is null)
        {
            return false;
        }

        var tasks = await client.ReadTasksAsync(token, cancellation);
        cancellation.ThrowIfCancellationRequested();
        TickTickCredentials.Write(token);
        SetToken(token, tasks);
        return true;
    }

    internal void Disconnect()
    {
        TickTickCredentials.Delete();
        SetToken(null);
    }

    private void SetToken(string? token, TickTickResult? fetched = null)
    {
        refresh?.Cancel();
        refresh = null;
        result = fetched;
        enabled = token is not null;
        requiresSignIn = false;
        SetNotice(fetched is not null ? ResultNotice(fetched) : enabled ? "Загружаем задачи…" : null);
        if (token is not null)
        {
            refresh = new CancellationTokenSource();
            _ = RefreshAsync(token, refresh, fetched is not null);
        }
    }

    private async Task RefreshAsync(string token, CancellationTokenSource source, bool alreadyLoaded)
    {
        var cancellation = source.Token;
        try
        {
            if (alreadyLoaded)
            {
                await Task.Delay(RefreshInterval, cancellation);
            }
            while (!cancellation.IsCancellationRequested)
            {
                try
                {
                    var fetched = await client.ReadTasksAsync(token, cancellation);
                    cancellation.ThrowIfCancellationRequested();
                    result = fetched;
                    SetNotice(ResultNotice(fetched));
                }
                catch (HttpRequestException error) when (!cancellation.IsCancellationRequested &&
                    error.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    requiresSignIn = true;
                    SetNotice("TickTick отклонил доступ. Войди снова или замени API-токен в настройках.");
                    return;
                }
                catch (Exception error) when (!cancellation.IsCancellationRequested &&
                    error is HttpRequestException or JsonException or IOException or OperationCanceledException)
                {
                    SetNotice(result is null ? "Не удалось загрузить задачи TickTick."
                        : "Обновление недоступно. Показаны последние загруженные задачи.");
                }

                await Task.Delay(RefreshInterval, cancellation);
            }
        }
        catch (Exception error) when (cancellation.IsCancellationRequested &&
            error is OperationCanceledException or HttpRequestException or IOException or JsonException or ObjectDisposedException)
        {
        }
        finally
        {
            if (ReferenceEquals(refresh, source))
            {
                refresh = null;
            }
            source.Dispose();
        }
    }

    private static string? ResultNotice(TickTickResult fetched) =>
        fetched.Incomplete ? "Не удалось загрузить часть задач." : null;

    private void SetNotice(string? message)
    {
        notice = message;
        view = null;
        Changed?.Invoke();
    }

    internal static TickTickBreakTask[] SelectTasks(TickTickResult result, DateOnly today) => result.Tasks
        .Where(task => task.Status == 0 && !string.IsNullOrWhiteSpace(task.Title))
        .Select(task => (Title: task.Title!, Due: task.DueDay(result.TimeZone)))
        .Where(task => task.Due is { } due && due <= today)
        .Select(task => new TickTickBreakTask(task.Title, task.Due!.Value, task.Due.Value < today))
        .OrderBy(task => task.DueDay)
        .ThenBy(task => task.Title, StringComparer.CurrentCultureIgnoreCase)
        .ToArray();

    public void Dispose()
    {
        refresh?.Cancel();
        http.Dispose();
    }
}
