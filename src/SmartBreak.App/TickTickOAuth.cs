using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace SmartBreak.App;

internal sealed class TickTickOAuth(HttpClient http)
{
    private const string AuthorizeUrl = "https://ticktick.com/oauth/authorize";
    private const string RegisterUrl = "https://api.ticktick.com/oauth/register";
    private const string TokenUrl = "https://api.ticktick.com/oauth/token";
    private const string CallbackPath = "/oauth/ticktick/";
    private const string ReadScope = "tasks:read";

    internal async Task<string?> SignInAsync(Action<Uri> openBrowser, CancellationToken cancellation)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var redirect = new Uri($"http://127.0.0.1:{port}{CallbackPath}");
        string state = RandomValue();
        string verifier = RandomValue();

        var registration = new
        {
            client_name = "SmartBreak",
            redirect_uris = new[] { redirect.AbsoluteUri },
            response_types = new[] { "code" },
            grant_types = new[] { "authorization_code" },
            token_endpoint_auth_method = "none",
            application_type = "native",
            scope = ReadScope
        };
        using var registrationBody = new StringContent(JsonSerializer.Serialize(registration), Encoding.UTF8, "application/json");
        var client = await ReadResponseAsync<Registration>(RegisterUrl, registrationBody, cancellation).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(client.ClientId) || client.AuthMethod != "none" ||
            client.RedirectUris?.Contains(redirect.AbsoluteUri, StringComparer.Ordinal) != true)
        {
            throw new JsonException("Unexpected TickTick OAuth client registration.");
        }

        string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var query = new Dictionary<string, string>
        {
            ["client_id"] = client.ClientId,
            ["response_type"] = "code",
            ["redirect_uri"] = redirect.AbsoluteUri,
            ["scope"] = ReadScope,
            ["state"] = state,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256"
        };
        var authorize = new UriBuilder(AuthorizeUrl)
        {
            Query = string.Join("&", query.Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value)}"))
        };
        cancellation.ThrowIfCancellationRequested();
        openBrowser(authorize.Uri);

        string? code = await ReceiveCodeAsync(listener, redirect, state, cancellation).ConfigureAwait(false);
        if (code is null)
        {
            return null;
        }

        using var tokenBody = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = client.ClientId,
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirect.AbsoluteUri,
            ["code_verifier"] = verifier
        });
        var token = await ReadResponseAsync<Token>(TokenUrl, tokenBody, cancellation).ConfigureAwait(false);
        return !string.IsNullOrWhiteSpace(token.AccessToken) &&
            string.Equals(token.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase)
            ? token.AccessToken : throw new JsonException("Unexpected TickTick OAuth token response.");
    }

    private async Task<T> ReadResponseAsync<T>(string url, HttpContent body, CancellationToken cancellation) where T : class
    {
        using var response = await http.PostAsync(url, body, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var content = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        return await JsonSerializer.DeserializeAsync<T>(content, cancellationToken: cancellation).ConfigureAwait(false)
            ?? throw new JsonException("Empty TickTick OAuth response.");
    }

    private static async Task<string?> ReceiveCodeAsync(TcpListener listener, Uri redirect, string state,
        CancellationToken cancellation)
    {
        while (true)
        {
            using var connection = await listener.AcceptTcpClientAsync(cancellation).ConfigureAwait(false);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            deadline.CancelAfter(TimeSpan.FromSeconds(4));
            var stream = connection.GetStream();
            NameValueCollection? query = null;
            try
            {
                query = ParseCallback(await ReadHeadersAsync(stream, deadline.Token).ConfigureAwait(false), redirect, state);
                string message = query is null ? "Этот ответ не относится к текущему входу."
                    : query["error"] is null ? "Ответ получен. Вернись в SmartBreak, чтобы завершить подключение."
                    : "TickTick не предоставил доступ. Вернись в SmartBreak.";
                await ReplyAsync(stream, message, query is not null, deadline.Token).ConfigureAwait(false);
            }
            catch (Exception error) when (!cancellation.IsCancellationRequested && error is IOException or OperationCanceledException)
            {
                // A browser can close its connection after delivering the callback.
            }

            if (query is not null)
            {
                cancellation.ThrowIfCancellationRequested();
                return query["error"] is null ? query["code"] : null;
            }
        }
    }

    private static async Task<string?> ReadHeadersAsync(Stream stream, CancellationToken cancellation)
    {
        var buffer = new byte[8192];
        int length = 0;
        while (length < buffer.Length)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(length), cancellation).ConfigureAwait(false);
            if (count == 0)
            {
                break;
            }
            length += count;
            int end = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8);
            if (end >= 0)
            {
                return Encoding.ASCII.GetString(buffer, 0, end);
            }
        }
        return null;
    }

    private static NameValueCollection? ParseCallback(string? header, Uri redirect, string state)
    {
        var lines = header?.Split("\r\n");
        if (lines is null || lines[0].Split(' ') is not ["GET", string target, "HTTP/1.1"] ||
            !target.StartsWith(CallbackPath + "?", StringComparison.Ordinal) ||
            !lines.Skip(1).Any(line => string.Equals(line, $"Host: {redirect.Authority}", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var query = HttpUtility.ParseQueryString(target[(CallbackPath.Length + 1)..]);
        if (query.GetValues("state") is not [string returnedState] || returnedState != state ||
            (query.GetValues("iss") is { } issuer && issuer is not ["https://ticktick.com"] and not ["https://ticktick.com/"]))
        {
            return null;
        }
        bool hasCode = query.GetValues("code") is [string code] && !string.IsNullOrWhiteSpace(code);
        bool hasError = query.GetValues("error") is [string error] && !string.IsNullOrWhiteSpace(error);
        return (hasCode && query.GetValues("error") is null) || (hasError && query.GetValues("code") is null) ? query : null;
    }

    private static async Task ReplyAsync(Stream stream, string message, bool accepted, CancellationToken cancellation)
    {
        byte[] body = Encoding.UTF8.GetBytes("SmartBreak\n\n" + message);
        string status = accepted ? "200 OK" : "400 Bad Request";
        byte[] header = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/plain; charset=utf-8\r\n" +
            $"Content-Length: {body.Length.ToString(CultureInfo.InvariantCulture)}\r\nCache-Control: no-store\r\n" +
            "Referrer-Policy: no-referrer\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(header, cancellation).ConfigureAwait(false);
        await stream.WriteAsync(body, cancellation).ConfigureAwait(false);
    }

    private static string RandomValue() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed record Registration([property: JsonPropertyName("client_id")] string ClientId,
        [property: JsonPropertyName("token_endpoint_auth_method")] string AuthMethod,
        [property: JsonPropertyName("redirect_uris")] string[]? RedirectUris);

    private sealed record Token([property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("token_type")] string TokenType);
}
