using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace SmartBreak.App;

internal static class SettingsActivation
{
    private static string PipeName => BrowserBridge.InstanceName + ".Settings";
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    private const byte OpenSettings = 1;

    internal static bool Request()
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, Options);
            pipe.Connect(4000);
            if (GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint processId))
            {
                AllowSetForegroundWindow(processId);
            }
            pipe.WriteByte(OpenSettings);
            return true;
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static async Task ListenAsync(Action activate, CancellationToken stop)
    {
        byte[] request = new byte[1];
        while (!stop.IsCancellationRequested)
        {
            using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, Options);
            try
            {
                await pipe.WaitForConnectionAsync(stop);
                using var exchange = CancellationTokenSource.CreateLinkedTokenSource(stop);
                exchange.CancelAfter(TimeSpan.FromSeconds(2));
                if (await pipe.ReadAsync(request, exchange.Token) == 1 && request[0] == OpenSettings)
                {
                    activate();
                }
            }
            catch (Exception error) when (error is IOException or OperationCanceledException)
            {
                // The requesting process can exit before it sends its request.
            }
        }
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
