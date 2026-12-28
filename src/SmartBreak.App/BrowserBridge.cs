using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SmartBreak.Core;

namespace SmartBreak.App;

internal static class BrowserBridge
{
    private const int ReportSize = 17;
    private const int MaxMessageSize = 1024;
    internal static string InstanceName { get; } = GetInstanceName();

    internal static async Task ListenAsync(Action<Guid, BrowserMeetingState> onReport, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            using var pipe = new NamedPipeServerStream(InstanceName, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.WaitForConnectionAsync(stop);
                using var exchange = CancellationTokenSource.CreateLinkedTokenSource(stop);
                exchange.CancelAfter(TimeSpan.FromSeconds(2));
                var report = new byte[ReportSize];
                await pipe.ReadExactlyAsync(report, exchange.Token);
                if (report[16] <= (byte)BrowserMeetingState.Meeting)
                {
                    onReport(new Guid(report.AsSpan(0, 16)), (BrowserMeetingState)report[16]);
                    await pipe.WriteAsync(new byte[] { 1 }, exchange.Token);
                }
            }
            catch (Exception error) when (error is IOException or OperationCanceledException)
            {
                // A browser process may exit or disconnect in the middle of a report.
            }
        }
    }

    internal static void RunNativeHost(Stream input, Stream output)
    {
        var header = new byte[4];
        while (input.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length)
        {
            int length = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (length is <= 0 or > MaxMessageSize)
            {
                return;
            }

            var message = new byte[length];
            input.ReadExactly(message);
            bool connected = TryReadReport(message, out var source, out var state) && Forward(source, state);
            var reply = JsonSerializer.SerializeToUtf8Bytes(new { connected });
            BinaryPrimitives.WriteInt32LittleEndian(header, reply.Length);
            output.Write(header);
            output.Write(reply);
            output.Flush();
        }
    }

    private static bool TryReadReport(byte[] message, out Guid source, out BrowserMeetingState state)
    {
        source = Guid.Empty;
        state = BrowserMeetingState.Idle;
        try
        {
            using var json = JsonDocument.Parse(message);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("source", out var id)
                || id.ValueKind != JsonValueKind.String
                || !id.TryGetGuid(out source)
                || source == Guid.Empty
                || !root.TryGetProperty("state", out var value)
                || value.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            switch (value.GetString())
            {
                case "idle": return true;
                case "joining": state = BrowserMeetingState.Joining; return true;
                case "meeting": state = BrowserMeetingState.Meeting; return true;
                default: return false;
            }
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool Forward(Guid source, BrowserMeetingState state)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", InstanceName, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var exchange = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            pipe.ConnectAsync(exchange.Token).GetAwaiter().GetResult();
            var report = new byte[ReportSize];
            source.TryWriteBytes(report.AsSpan(0, 16));
            report[16] = (byte)state;
            pipe.WriteAsync(report, exchange.Token).AsTask().GetAwaiter().GetResult();
            var reply = new byte[1];
            pipe.ReadExactlyAsync(reply, exchange.Token).AsTask().GetAwaiter().GetResult();
            return reply[0] == 1;
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            if (error is not OperationCanceledException)
            {
                Console.Error.WriteLine($"SmartBreak native messaging: {error.Message}");
            }
            return false;
        }
    }

    private static string GetInstanceName()
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        return $"SmartBreak.{identity.User?.Value}.{process.SessionId}";
    }
}
