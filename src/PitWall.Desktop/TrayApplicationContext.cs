using PitWall.Server.Hosting;
using PitWall.Core;

namespace PitWall.Desktop;

public sealed class TrayApplicationContext : ApplicationContext
{
    private readonly Form _dispatcher;
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly Uri _url;
    private readonly IAppShutdown _shutdown;
    private readonly HostingLifetime _lifetime;
    private readonly SingleInstanceCoordinator _instance;
    private readonly Action _requestRestart;
    private readonly Action? _showConsole;
    private readonly CancellationTokenSource _openSignalCancellation = new();
    private int _exitRequested;

    public TrayApplicationContext(
        Uri url,
        Icon icon,
        IHostApplicationLifetime lifetime,
        IAppShutdown shutdown,
        SingleInstanceCoordinator instance,
        Action requestRestart,
        Action? showConsole = null)
    {
        _url = url;
        _shutdown = shutdown;
        _instance = instance;
        _requestRestart = requestRestart;
        _showConsole = showConsole;
        _dispatcher = new Form
        {
            Text = "PitWall · F1 工程师台",
            ShowInTaskbar = false,
            WindowState = FormWindowState.Minimized,
            Visible = false,
        };
        _dispatcher.CreateControl();
        MainForm = _dispatcher;

        _menu = new ContextMenuStrip();
        _menu.Items.Add("打开 PitWall", null, (_, _) => OpenBrowser());
        if (_showConsole is not null)
        {
            _menu.Items.Add("打开控制台", null, (_, _) => _showConsole());
        }
        _menu.Items.Add("打开连接设置", null, (_, _) => OpenConnectionSettings());
        _menu.Items.Add("重启本机服务", null, (_, _) => ConfirmRestart());
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("退出", null, (_, _) => RequestShutdown());

        _notifyIcon = new NotifyIcon
        {
            Icon = icon,
            Text = $"PitWall {DisclaimerCatalog.AppVersion} · 本机运行中",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => OpenBrowser();

        _lifetime = new HostingLifetime(lifetime, () => _dispatcher.BeginInvoke(ExitFromHost));
        _ = Task.Run(ListenForSecondInstance);
    }

    private void ListenForSecondInstance()
    {
        while (!_openSignalCancellation.IsCancellationRequested)
        {
            if (_instance.WaitForOpenRequest(TimeSpan.FromMilliseconds(300)))
            {
                if (!_dispatcher.IsDisposed)
                {
                    _dispatcher.BeginInvoke(OpenBrowser);
                }
            }
        }
    }

    public void OpenBrowser()
    {
        if (!BrowserLauncher.TryOpen(_url))
        {
            _notifyIcon.BalloonTipTitle = "无法打开默认浏览器";
            _notifyIcon.BalloonTipText = $"请手动打开 {_url.AbsoluteUri}";
            _notifyIcon.ShowBalloonTip(5000);
        }
    }

    private void OpenConnectionSettings()
    {
        var settings = new Uri(_url, "settings?section=connection");
        if (!BrowserLauncher.TryOpen(settings))
        {
            _notifyIcon.BalloonTipTitle = "无法打开连接设置";
            _notifyIcon.BalloonTipText = $"请手动打开 {settings.AbsoluteUri}";
            _notifyIcon.ShowBalloonTip(5000);
        }
    }

    private void ConfirmRestart()
    {
        var choice = MessageBox.Show(
            "重启本机服务会短暂断开网页并重新读取已保存的端口设置；不会向游戏发送指令。\r\n\r\n继续重启？",
            "PitWall · 重启本机服务",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (choice == DialogResult.Yes)
        {
            _requestRestart();
        }
    }

    private void RequestShutdown()
    {
        if (Interlocked.Exchange(ref _exitRequested, 1) == 0)
        {
            _shutdown.RequestExit();
        }
    }

    private void ExitFromHost()
    {
        if (Interlocked.Exchange(ref _exitRequested, 1) == 0)
        {
            _lifetime.Dispose();
        }

        ExitThreadCore();
    }

    protected override void ExitThreadCore()
    {
        _lifetime.Dispose();
        _openSignalCancellation.Cancel();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _dispatcher.Dispose();
        base.ExitThreadCore();
    }

    private sealed class HostingLifetime : IDisposable
    {
        private readonly CancellationTokenRegistration _registration;

        public HostingLifetime(IHostApplicationLifetime lifetime, Action onStopping)
        {
            _registration = lifetime.ApplicationStopping.Register(onStopping);
        }

        public void Dispose() => _registration.Dispose();
    }
}
