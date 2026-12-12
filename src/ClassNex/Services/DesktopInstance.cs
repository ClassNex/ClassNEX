using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Avalonia.Threading;
using Microsoft.Win32.SafeHandles;

namespace ClassNex.Services;

internal sealed class DesktopInstance : IDisposable
{
    private static readonly string Name = InstanceName();
    private readonly Mutex _mutex = new(false, @"Local\" + Name);
    private readonly CancellationTokenSource _stop = new();
    internal static DesktopInstance? Current { get; private set; }
    internal bool Owner { get; private set; }

    private static string InstanceName()
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        var key = $"ClassNex.Desktop.{identity.User!.Value}.{process.SessionId}";
#if DEBUG
        if (App.IsPreviewInstallation() || File.Exists(Path.Combine(AppContext.BaseDirectory, "..", ".classnex-review")) ||
            File.Exists(Path.Combine(AppContext.BaseDirectory, ".native-verify-owner")) && File.Exists(Path.Combine(SettingsService.DataDirectory, ".native-verify")))
            key += "." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(SettingsService.DataDirectory.ToUpperInvariant())));
#endif
        return key;
    }

    internal DesktopInstance(bool wait)
    {
        try { Owner = _mutex.WaitOne(wait ? 15000 : 0); }
        catch (AbandonedMutexException) { Owner = true; }
        Current = this;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle handle, out int pid);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int pid);

    internal enum Command : byte { Show = 1, Hide, Settings, Profile, Restart, Ready }

    internal static async Task SendAsync(Command operation, CancellationToken cancel = default, int? expected = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        using var client = new NamedPipeClientStream(".", Name, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
        await client.ConnectAsync(timeout.Token);
        if (!GetNamedPipeServerProcessId(client.SafePipeHandle, out var pid) || pid == Environment.ProcessId)
            throw new IOException("无法确认原实例的进程。最后一次操作未执行。");
        using var owner = Process.GetProcessById(pid);
        var started = owner.StartTime;
        if (!string.Equals(Path.GetFileName(owner.MainModule?.FileName), Path.GetFileName(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase))
            throw new IOException("响应的程序不是 ClassNEX。");
        var reply = new byte[13];
        await client.ReadExactlyAsync(reply, timeout.Token);
        if (expected.HasValue && expected != pid || BitConverter.ToInt32(reply, 1) != pid || BitConverter.ToInt64(reply, 5) != started.ToUniversalTime().Ticks)
            throw new IOException("原实例已发生变化，请重试。");
        _ = AllowSetForegroundWindow(pid);
        await client.WriteAsync(new byte[] { (byte)operation }, timeout.Token);
        await client.ReadExactlyAsync(reply.AsMemory(0, 1), timeout.Token);
        if (reply[0] != 1) throw new IOException("原实例正在完成首次设置或暂时无法处理请求，请稍后重试。");
        if (operation != Command.Restart) return;
        using var exit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try { await owner.WaitForExitAsync(exit.Token); }
        catch (OperationCanceledException) { throw new TimeoutException("原实例未在 15 秒内退出，没有启动新的实例。"); }
        var replacement = StartReplacement();
        try { await SendAsync(Command.Ready, default, replacement); }
        catch (Exception ex) { throw new IOException("原实例已退出，但新实例尚未确认就绪，请检查启动状态。", ex); }
    }

    internal static int StartReplacement()
    {
        using var next = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--waitMutex") { UseShellExecute = false })
            ?? throw new IOException("未能启动 ClassNEX，请检查程序路径与权限。");
        return next.Id;
    }

    internal void Listen(Func<Command, bool> handle)
    {
        var token = _stop.Token;
        _ = Task.Run(() => ServeAsync(handle, token));
    }

    private static async Task ServeAsync(Func<Command, bool> handle, CancellationToken stop)
    {
        using var process = Process.GetCurrentProcess();
        var reply = new byte[13];
        BitConverter.GetBytes(process.Id).CopyTo(reply, 1);
        BitConverter.GetBytes(process.StartTime.ToUniversalTime().Ticks).CopyTo(reply, 5);
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop);
                using var request = CancellationTokenSource.CreateLinkedTokenSource(stop);
                request.CancelAfter(5000);
                await pipe.WriteAsync(reply, request.Token);
                var input = new byte[1];
                await pipe.ReadExactlyAsync(input, request.Token);
                var command = (Command)input[0];
                var ok = await Dispatcher.UIThread.InvokeAsync(() => command == Command.Ready || handle(command), DispatcherPriority.Normal, request.Token);
                reply[0] = ok ? (byte)1 : (byte)0;
                await pipe.WriteAsync(reply.AsMemory(0, 1), request.Token);
                if (ok && command == Command.Restart)
                {
                    Dispatcher.UIThread.Post(App.ExitApp);
                    return;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Trace.TraceError("Instance communication: {0}", ex.Message);
                if (!stop.IsCancellationRequested) await Task.Delay(200);
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
        if (Owner) _mutex.ReleaseMutex();
        _mutex.Dispose();
        Current = null;
    }
}
