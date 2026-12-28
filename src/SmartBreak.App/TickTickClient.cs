using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace SmartBreak.App;

internal sealed record TickTickTask(string Id, string? ProjectId, string? Title, string? DueDate,
    int Status, JsonElement IsAllDay, string? TimeZone)
{
    internal DateOnly? DueDay(TimeZoneInfo accountZone)
    {
        if (!DateTimeOffset.TryParse(DueDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var due))
        {
            return null;
        }

        bool allDay = IsAllDay.ValueKind == JsonValueKind.True ||
            (IsAllDay.ValueKind == JsonValueKind.String && string.Equals(IsAllDay.GetString(), "true", StringComparison.OrdinalIgnoreCase));
        if (allDay)
        {
            var taskZone = FindTimeZone(TimeZone);
            return DateOnly.FromDateTime(taskZone is null ? due.Date : TimeZoneInfo.ConvertTime(due, taskZone).DateTime);
        }
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(due, accountZone).DateTime);
    }

    internal static TimeZoneInfo? FindTimeZone(string? id) =>
        !string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : null;
}

internal sealed record TickTickResult(IEnumerable<TickTickTask> Tasks, TimeZoneInfo TimeZone, bool Incomplete);

internal sealed class TickTickClient(HttpClient http)
{
    private const int FilterLimit = 200;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal async Task<TickTickResult> ReadTasksAsync(string token, CancellationToken cancellation)
    {
        var all = await ReadAsync<TickTickTask[]>(token, HttpMethod.Post, "task/filter", cancellation,
            new TaskFilter(null)).ConfigureAwait(false);

        var preferencesRequest = TryReadAsync<Preferences>(token, HttpMethod.Post, "preference", cancellation);
        var projects = await TryReadAsync<Project[]>(token, HttpMethod.Get, "project", cancellation).ConfigureAwait(false);
        var preferences = await preferencesRequest.ConfigureAwait(false);
        var timeZone = TickTickTask.FindTimeZone(preferences?.TimeZone) ?? TimeZoneInfo.Local;
        var tasks = new Dictionary<string, TickTickTask>(StringComparer.Ordinal);
        AddTasks(all, tasks);

        // The global filter can be truncated and some accounts return only Inbox with an omitted projectIds.
        var seen = all.Select(task => task.ProjectId).ToHashSet(StringComparer.Ordinal);
        bool capped = all.Length >= FilterLimit;
        bool incomplete = projects is null;
        if (projects is not null)
        {
            var remainingProjects = projects.Select(project => project.Id)
                .Where(id => !string.IsNullOrWhiteSpace(id) && (capped || !seen.Contains(id)))
                .Distinct(StringComparer.Ordinal);
            foreach (var group in remainingProjects.Chunk(50))
            {
                var matching = await TryReadAsync<TickTickTask[]>(token, HttpMethod.Post, "task/filter", cancellation,
                    new TaskFilter(group)).ConfigureAwait(false);
                if (matching is null)
                {
                    incomplete = true;
                    continue;
                }

                if (matching.Length < FilterLimit)
                {
                    AddTasks(matching, tasks);
                    continue;
                }

                foreach (string project in group)
                {
                    incomplete |= !await ReadProjectAsync(project, token, tasks, cancellation).ConfigureAwait(false);
                }
            }
        }

        if (capped)
        {
            incomplete |= !await ReadProjectAsync("inbox", token, tasks, cancellation).ConfigureAwait(false);
        }
        return new TickTickResult(tasks.Values, timeZone, incomplete);
    }

    private async Task<bool> ReadProjectAsync(string project, string token, Dictionary<string, TickTickTask> tasks,
        CancellationToken cancellation)
    {
        var data = await TryReadAsync<ProjectData>(token, HttpMethod.Get, $"project/{Uri.EscapeDataString(project)}/data",
            cancellation).ConfigureAwait(false);
        if (data?.Tasks is not { } found)
        {
            return false;
        }

        AddTasks(found, tasks);
        return true;
    }

    private static void AddTasks(IEnumerable<TickTickTask> source, Dictionary<string, TickTickTask> tasks)
    {
        foreach (var task in source)
        {
            if (!string.IsNullOrWhiteSpace(task.Id))
            {
                tasks[task.Id] = task;
            }
        }
    }

    private async Task<T?> TryReadAsync<T>(string token, HttpMethod method, string path, CancellationToken cancellation,
        object? body = null) where T : class
    {
        try
        {
            return await ReadAsync<T>(token, method, path, cancellation, body).ConfigureAwait(false);
        }
        catch (Exception error) when (!cancellation.IsCancellationRequested &&
            error is HttpRequestException or JsonException or IOException or OperationCanceledException)
        {
            return null;
        }
    }

    private async Task<T> ReadAsync<T>(string token, HttpMethod method, string path, CancellationToken cancellation,
        object? body = null) where T : class
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        }
        using var response = await http.SendAsync(request, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var content = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        return await JsonSerializer.DeserializeAsync<T>(content, JsonOptions, cancellation).ConfigureAwait(false)
            ?? throw new JsonException("Empty TickTick response.");
    }

    private sealed record TaskFilter([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? ProjectIds)
    {
        public int[] Status { get; } = [0];
    }

    private sealed record Project(string Id);
    private sealed record ProjectData(TickTickTask[]? Tasks);
    private sealed record Preferences(string? TimeZone);
}
