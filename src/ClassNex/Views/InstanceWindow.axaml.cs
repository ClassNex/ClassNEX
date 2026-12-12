using Avalonia.Controls;
using Avalonia.Interactivity;
using ClassNex.Services;

namespace ClassNex.Views;

public partial class InstanceWindow : Window
{
    private readonly CancellationTokenSource _closed = new();
    public InstanceWindow()
    {
        InitializeComponent();
        PromptBody.SizeChanged += (_, e) =>
        {
            if (e.NewSize.Height > 0) Height = Math.Ceiling(e.NewSize.Height);
        };
        Closing += (_, e) => { if (!CancelButton.IsEnabled && !e.IsProgrammatic) e.Cancel = true; };
        Closed += (_, _) => _closed.Cancel();
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close();
    private void Restore(object? sender, RoutedEventArgs e) => Send(DesktopInstance.Command.Show);
    private void Restart(object? sender, RoutedEventArgs e) => Send(DesktopInstance.Command.Restart);

    private async void Send(DesktopInstance.Command command)
    {
        if (!RestartButton.IsEnabled) return;
        RestartButton.IsEnabled = ShowButton.IsEnabled = false;
        CancelButton.IsEnabled = command != DesktopInstance.Command.Restart;
        Status.IsVisible = true;
        Status.Text = CancelButton.IsEnabled ? "正在等待原实例响应…" : "正在重启 ClassNEX，请稍候…";
        try
        {
            await DesktopInstance.SendAsync(command, _closed.Token);
            CancelButton.IsEnabled = true;
            if (!_closed.IsCancellationRequested) Close();
        }
        catch (Exception ex)
        {
            if (_closed.IsCancellationRequested) return;
            Status.Text = ex switch
            {
                OperationCanceledException => "原实例尚未就绪或通信超时，请稍后再试。",
                UnauthorizedAccessException => "权限不足，请以和原实例相同的用户和权限启动。",
                _ => "操作失败：" + ex.Message
            };
            CancelButton.IsEnabled = RestartButton.IsEnabled = ShowButton.IsEnabled = true;
        }
    }
}
