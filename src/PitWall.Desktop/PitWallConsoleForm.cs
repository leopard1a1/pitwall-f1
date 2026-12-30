using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Desktop;

/// <summary>
/// The single desktop window for both startup configuration and running service control.
/// Starting/restarting/stopping updates this form in place; it is never replaced by a second window.
/// </summary>
internal sealed class PitWallConsoleForm : Form
{
    private readonly PitWallRuntime _runtime;
    private readonly Action _openLog;
    private readonly ComboBox _game;
    private readonly NumericUpDown _webPort;
    private readonly NumericUpDown _telemetryPort;
    private readonly Label _status;
    private readonly Label _url;
    private readonly Label _notice;
    private readonly Label _environment;
    private readonly Button _primary;
    private readonly Button _log;
    private readonly Button _restart;
    private readonly Button _exit;
    private readonly System.Windows.Forms.Timer _poll;
    private readonly bool _openBrowserOnStart;
    private PitWallServiceState _lastState = PitWallServiceState.Stopped;
    private bool _allowClose;
    private bool _busy;
   private bool _initializing = true;

   public PitWallConsoleForm(
        PitWallSettings settings,
        PitWallRuntime runtime,
        Icon icon,
        Action openLog,
        bool openBrowserOnStart = true)
   {
        _runtime = runtime;
        _openLog = openLog;
        _openBrowserOnStart = openBrowserOnStart;
       Icon = icon;
       Text = "PitWall 控制台";
       ClientSize = new Size(520, 540);
       MinimumSize = new Size(540, 580);
       BackColor = StartupSettingsForm.Background;
       ForeColor = StartupSettingsForm.TextColor;
       Font = new Font("Segoe UI", 9.5f);
       FormBorderStyle = FormBorderStyle.Sizable;
       MaximizeBox = true;
       MinimizeBox = true;
       ShowInTaskbar = true;
       StartPosition = FormStartPosition.CenterScreen;

       Controls.Add(Label("PitWall", 24, 16, 470, 48, 27f, FontStyle.Bold, Color.White));
       Controls.Add(Label(
           $"F1 工程师台 · 服务控制 · 版本 {DisclaimerCatalog.AppVersion}",
           24,
           66,
           470,
           22,
           10f,
           FontStyle.Regular,
           StartupSettingsForm.Muted));
       _status = Label("服务未启动", 24, 94, 470, 24, 11f, FontStyle.Bold, StartupSettingsForm.Cyan);
       _url = Label("准备就绪后启动本机服务", 24, 120, 470, 22, 10f, FontStyle.Regular, Color.FromArgb(200, 210, 216));
       Controls.Add(_status);
       Controls.Add(_url);

       var gameLabel = Label("游戏", 24, 159, 190, 24, 10f, FontStyle.Regular, StartupSettingsForm.TextColor);
       _game = new ComboBox
       {
           DropDownStyle = ComboBoxStyle.DropDownList,
           FlatStyle = FlatStyle.Flat,
           BackColor = StartupSettingsForm.Field,
           ForeColor = StartupSettingsForm.TextColor,
           Location = new Point(234, 155),
           Width = 250,
           AccessibleName = "游戏",
           Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
       };
       _game.Items.AddRange(["F1 25 · 实时遥测", "F1 24 · 本地方案", "F1 23 · 本地方案"]);
       _game.SelectedIndex = settings.DefaultGame switch
       {
           GameTitle.F1_24 => 1,
           GameTitle.F1_23 => 2,
           _ => 0,
       };
       Controls.Add(gameLabel);
       Controls.Add(_game);
       Controls.Add(Label(
            "F1 25 实时解码；F1 24/23 仅本地方案。改游戏或端口后重启生效。",
           24,
           186,
           490,
           22,
           8.5f,
           FontStyle.Regular,
           StartupSettingsForm.Amber));

       Controls.Add(Label("网页访问端口（TCP）", 24, 222, 200, 24, 10f, FontStyle.Regular, StartupSettingsForm.TextColor));
       _webPort = PortInput(settings.WebPort, 234, 218, "WebPort");
       Controls.Add(_webPort);
       Controls.Add(Label("游戏数据端口（UDP）", 24, 262, 200, 24, 10f, FontStyle.Regular, StartupSettingsForm.TextColor));
       _telemetryPort = PortInput(settings.TelemetryPort, 234, 258, "TelemetryPort");
       Controls.Add(_telemetryPort);

       _notice = Label(
            "默认 TCP 8710 / UDP 20777（1–65535）；启动前会检查端口可用。",
           24,
           294,
           480,
           40,
           9f,
           FontStyle.Regular,
           StartupSettingsForm.Muted);
       Controls.Add(_notice);

       var restricted = ProcessIntegrity.IsRestricted;
       _environment = Label(
           restricted
                ? "受限模式：托盘或自动浏览器可能被限制。请改用普通目录副本启动。"
                : "托盘图标在右下角通知区域；最小化到任务栏，关闭窗口隐藏到托盘。",
           24,
           336,
           480,
           48,
           9f,
           FontStyle.Regular,
           restricted ? StartupSettingsForm.Amber : StartupSettingsForm.Muted);
       Controls.Add(_environment);

       _primary = DarkButton("保存并启动", new Point(24, 398), new Size(222, 44), true);
       _primary.Click += async (_, _) => await PrimaryAsync();
       _log = DarkButton("打开日志", new Point(260, 398), new Size(236, 44), false);
       _log.Click += (_, _) => _openLog();
       _restart = DarkButton("重启服务", new Point(24, 454), new Size(222, 44), false);
       _restart.Click += async (_, _) => await RestartAsync(confirm: true);
       _exit = DarkButton("退出", new Point(260, 454), new Size(236, 44), false);
       _exit.Click += async (_, _) => await ExitAsync();
       _primary.Anchor = _log.Anchor = _restart.Anchor = _exit.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
       Controls.AddRange([_primary, _log, _restart, _exit]);

       _poll = new System.Windows.Forms.Timer { Interval = 600 };
       _poll.Tick += (_, _) => ApplyState(syncFields: false);
       _poll.Start();
       _runtime.Changed += OnRuntimeChanged;
       _runtime.ExitRequested += OnRuntimeExitRequested;
       Shown += (_, _) =>
       {
           _initializing = false;
           ApplyState(syncFields: false);
       };
       FormClosing += OnConsoleClosing;
   }

   public void ShowConsole()
   {
       if (IsDisposed)
       {
           return;
       }

       if (!Visible)
       {
           Show();
       }

       if (WindowState == FormWindowState.Minimized)
       {
           WindowState = FormWindowState.Normal;
       }

       Activate();
       BringToFront();
   }

   public void CloseFromHost()
   {
       _allowClose = true;
       Close();
   }

   private static Label Label(
       string text,
       int left,
       int top,
       int width,
       int height,
       float size,
       FontStyle style,
       Color color) => new()
       {
           Text = text,
           AutoSize = false,
           Location = new Point(left, top),
           Size = new Size(width, height),
           BackColor = Color.Transparent,
           ForeColor = color,
           Font = new Font("Segoe UI", size, style),
           UseMnemonic = false,
           Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
       };

   private static NumericUpDown PortInput(int value, int left, int top, string accessibleName) => new()
   {
       Minimum = 1,
       Maximum = 65535,
       Value = Math.Clamp(value, 1, 65535),
       Location = new Point(left, top),
       Width = 156,
       BackColor = StartupSettingsForm.Field,
       ForeColor = StartupSettingsForm.TextColor,
       BorderStyle = BorderStyle.FixedSingle,
       ThousandsSeparator = false,
       AccessibleName = accessibleName,
       TextAlign = HorizontalAlignment.Left,
   };

   private static Button DarkButton(string text, Point location, Size size, bool primary)
   {
       var button = new Button
       {
           Text = text,
           Location = location,
           Size = size,
           FlatStyle = FlatStyle.Flat,
           UseVisualStyleBackColor = false,
           BackColor = primary ? StartupSettingsForm.Accent : StartupSettingsForm.Panel,
           ForeColor = Color.White,
           Font = new Font("Segoe UI", 10.5f, primary ? FontStyle.Bold : FontStyle.Regular),
           Cursor = Cursors.Hand,
       };
       button.FlatAppearance.BorderSize = primary ? 0 : 1;
       button.FlatAppearance.BorderColor = StartupSettingsForm.Border;
       button.FlatAppearance.MouseOverBackColor = primary
           ? Color.FromArgb(255, 59, 48)
           : Color.FromArgb(23, 33, 40);
       return button;
   }

   private void OnRuntimeChanged()
   {
       if (IsDisposed)
       {
           return;
       }

       if (InvokeRequired)
       {
           BeginInvoke(new Action(() => ApplyState(syncFields: false)));
       }
       else
       {
           ApplyState(syncFields: false);
       }
   }

   private void OnRuntimeExitRequested()
   {
       if (IsDisposed)
       {
           return;
       }

       if (InvokeRequired)
       {
           BeginInvoke(new Action(CloseFromHost));
       }
       else
       {
           CloseFromHost();
       }
   }

   private async Task PrimaryAsync()
   {
       if (_busy)
       {
           return;
       }

       var snapshot = _runtime.Snapshot;
       if (snapshot.State == PitWallServiceState.Running)
       {
           if (!BrowserLauncher.TryOpen(snapshot.Url!))
           {
               MessageBox.Show(
                   $"无法打开默认浏览器，请手动访问：\n{snapshot.Url!.AbsoluteUri}",
                   "PitWall 控制台",
                   MessageBoxButtons.OK,
                   MessageBoxIcon.Warning);
           }

           return;
       }

       await StartOrRestartAsync();
   }

   private async Task StartOrRestartAsync()
   {
       if (_busy)
       {
           return;
       }

       if (!TryBuildSettings(out var settings, out var error))
       {
           _notice.Text = error!;
           _notice.ForeColor = Color.FromArgb(255, 128, 120);
           return;
       }

       _busy = true;
       ApplyState(syncFields: false);
       try
       {
           await _runtime.StartAsync(settings);
       }
       finally
       {
           _busy = false;
           ApplyState(syncFields: true);
       }
   }

   private async Task RestartAsync(bool confirm)
   {
       if (_busy || _runtime.Snapshot.State != PitWallServiceState.Running)
       {
           return;
       }

       if (!TryBuildSettings(out var settings, out var error))
       {
           _notice.Text = error!;
           _notice.ForeColor = Color.FromArgb(255, 128, 120);
           return;
       }

       if (confirm)
       {
           var choice = MessageBox.Show(
               "重启会短暂断开网页并应用当前窗口中的游戏和端口设置。接收进行中不能重启。\r\n\r\n继续重启服务？",
               "PitWall · 重启服务",
               MessageBoxButtons.YesNo,
               MessageBoxIcon.Question);
           if (choice != DialogResult.Yes)
           {
               return;
           }
       }

       _busy = true;
       ApplyState(syncFields: false);
       try
       {
           await _runtime.RestartAsync(settings);
       }
       finally
       {
           _busy = false;
           ApplyState(syncFields: true);
       }
   }

   private async Task ExitAsync()
   {
       var snapshot = _runtime.Snapshot;
       if (snapshot.State is PitWallServiceState.Running or PitWallServiceState.Starting or PitWallServiceState.Restarting)
       {
           var choice = MessageBox.Show(
               "退出并停止服务会关闭本机网页服务和托盘图标；进行中的场次会按现有规则封存为未完成，不会写入游戏。\r\n\r\n继续退出？",
               "PitWall · 退出",
               MessageBoxButtons.YesNo,
               MessageBoxIcon.Question);
           if (choice != DialogResult.Yes)
           {
               return;
           }

           await _runtime.RequestExitAsync();
       }
       else
       {
           CloseFromHost();
       }
   }

   private bool TryBuildSettings(out PitWallSettings settings, out string? error)
   {
       settings = _runtime.Snapshot.Settings with
       {
           DefaultGame = _game.SelectedIndex switch
           {
               1 => GameTitle.F1_24,
               2 => GameTitle.F1_23,
               _ => GameTitle.F1_25,
           },
           WebPort = (int)_webPort.Value,
           TelemetryPort = (int)_telemetryPort.Value,
       };
       if (settings.Revision == _runtime.Snapshot.Settings.Revision &&
           !settings.Equals(_runtime.Snapshot.Settings))
       {
           settings = settings with { Revision = settings.Revision + 1 };
       }

       try
       {
           SettingsValidator.ThrowIfInvalid(settings);
           error = null;
           return true;
       }
       catch (SettingsValidationException exception)
       {
           error = string.Join("；", exception.Errors.Select(item => item.Message));
           return false;
       }
   }

   private bool FormMatchesRuntime()
   {
       if (_initializing)
       {
           return true;
       }

       var snapshot = _runtime.Snapshot.Settings;
       return (int)_webPort.Value == snapshot.WebPort &&
           (int)_telemetryPort.Value == snapshot.TelemetryPort &&
           GameFromSelectedIndex() == snapshot.DefaultGame;
   }

   private GameTitle GameFromSelectedIndex() => _game.SelectedIndex switch
   {
       1 => GameTitle.F1_24,
       2 => GameTitle.F1_23,
       _ => GameTitle.F1_25,
   };

   private void ApplyState(bool syncFields)
   {
       if (IsDisposed)
       {
           return;
       }

       var snapshot = _runtime.Snapshot;
       var state = snapshot.State;
       var running = state == PitWallServiceState.Running;
       var transitioning = state is PitWallServiceState.Starting or PitWallServiceState.Restarting or PitWallServiceState.Stopping;
       if (syncFields && state == PitWallServiceState.Running && _lastState != PitWallServiceState.Running)
       {
           SyncFields(snapshot.Settings);
       }

       var fieldsEditable = state is PitWallServiceState.Stopped or PitWallServiceState.Failed ||
           (running && !snapshot.Receiving);
       _game.Enabled = fieldsEditable;
       _webPort.Enabled = fieldsEditable;
       _telemetryPort.Enabled = fieldsEditable;

       _status.Text = state switch
       {
           PitWallServiceState.Running => $"服务运行中 · {snapshot.Url!.AbsoluteUri.TrimEnd('/')}",
           PitWallServiceState.Starting => "正在启动服务…",
           PitWallServiceState.Restarting => "正在重启服务…",
           PitWallServiceState.Stopping => "正在停止服务…",
           PitWallServiceState.Failed => "服务启动失败",
           _ => "服务未启动",
       };
       _status.ForeColor = state switch
       {
           PitWallServiceState.Running => StartupSettingsForm.Cyan,
           PitWallServiceState.Failed => Color.FromArgb(255, 128, 120),
           _ => StartupSettingsForm.Cyan,
       };
       _url.Text = running
           ? $"{snapshot.Url!.AbsoluteUri} · 游戏 {GameLabel(snapshot.Settings.DefaultGame)} · TCP {snapshot.Settings.WebPort} / UDP {snapshot.Settings.TelemetryPort}"
           : state == PitWallServiceState.Failed
               ? "修正设置后可再次启动；窗口不会关闭。"
               : "准备就绪后启动本机服务；窗口不会切换。";

       _busy = _busy && transitioning;
       _primary.Text = state switch
       {
           PitWallServiceState.Running => "打开 PitWall",
           PitWallServiceState.Starting => "正在启动…",
           PitWallServiceState.Restarting => "正在重启…",
           PitWallServiceState.Stopping => "正在停止…",
           PitWallServiceState.Failed => "重试启动",
           _ => "保存并启动",
       };
       _primary.Enabled = !transitioning && !_busy;
       _log.Enabled = state != PitWallServiceState.Stopping;
       _restart.Enabled = running && !snapshot.Receiving && !transitioning && !_busy;
       _restart.Text = running ? "重启服务" : "重启服务";
       _exit.Text = running || transitioning ? "退出并停止服务" : "退出";
       _exit.Enabled = !transitioning && !_busy;

       if (snapshot.Error is not null)
       {
           _notice.Text = snapshot.Error;
           _notice.ForeColor = Color.FromArgb(255, 128, 120);
       }
       else if (running && snapshot.Receiving)
       {
           _notice.Text = "接收进行中：游戏和端口字段已锁定，停止接收后才能修改或重启。";
           _notice.ForeColor = StartupSettingsForm.Amber;
       }
       else if (running && !FormMatchesRuntime())
       {
           _notice.Text = "设置已修改：点击“重启服务”后会保存当前游戏和端口设置并重新启动。";
           _notice.ForeColor = StartupSettingsForm.Amber;
       }
       else if (state == PitWallServiceState.Running)
       {
           _notice.Text = "服务已运行；可以继续填写下一次重启要用的游戏或端口。";
           _notice.ForeColor = StartupSettingsForm.Muted;
       }
       else if (!transitioning && state != PitWallServiceState.Failed)
       {
            _notice.Text = "默认 TCP 8710 / UDP 20777（1–65535）；启动前会检查端口可用。";
           _notice.ForeColor = StartupSettingsForm.Muted;
       }
       else if (!transitioning && state == PitWallServiceState.Failed)
       {
           _notice.Text = "启动失败；已填写内容保留，可修改后重试。";
           _notice.ForeColor = Color.FromArgb(255, 128, 120);
       }

        if (running && _tray is null)
       {
           EnsureTray();
       }
        else if ((state is PitWallServiceState.Stopped or PitWallServiceState.Failed) && _tray is not null)
       {
           DisposeTray();
       }

        var wasRunning = _lastState == PitWallServiceState.Running;
        _lastState = state;
        if (running && !wasRunning && _openBrowserOnStart)
        {
            OpenBrowser();
        }
   }

   private void SyncFields(PitWallSettings settings)
   {
       _initializing = true;
       try
       {
           _game.SelectedIndex = settings.DefaultGame switch
           {
               GameTitle.F1_24 => 1,
               GameTitle.F1_23 => 2,
               _ => 0,
           };
           _webPort.Value = Math.Clamp(settings.WebPort, 1, 65535);
           _telemetryPort.Value = Math.Clamp(settings.TelemetryPort, 1, 65535);
       }
       finally
       {
           _initializing = false;
       }
   }

   private void EnsureTray()
   {
       var menu = new ContextMenuStrip();
       menu.Items.Add("打开 PitWall", null, (_, _) => OpenBrowser());
       menu.Items.Add("打开控制台", null, (_, _) => ShowConsole());
       menu.Items.Add("打开连接设置", null, (_, _) => OpenConnectionSettings());
       menu.Items.Add("重启本机服务", null, async (_, _) =>
       {
           if (_runtime.Snapshot.State == PitWallServiceState.Running)
           {
               await RestartAsync(confirm: true);
           }
       });
       menu.Items.Add(new ToolStripSeparator());
       menu.Items.Add("退出", null, async (_, _) => await ExitAsync());
       var notify = new NotifyIcon
       {
           Icon = Icon,
           Text = $"PitWall {DisclaimerCatalog.AppVersion} · 本机运行中",
           ContextMenuStrip = menu,
           Visible = true,
       };
       notify.DoubleClick += (_, _) => OpenBrowser();
       _tray = notify;
       _menu = menu;
   }

    private NotifyIcon? _tray;
    private ContextMenuStrip? _menu;

   private void DisposeTray()
   {
       if (_tray is not null)
       {
           _tray.Visible = false;
           _tray.Dispose();
           _tray = null;
       }

       _menu?.Dispose();
       _menu = null;
   }

   private void OpenBrowser()
   {
       var url = _runtime.Snapshot.Url;
       if (url is not null && !BrowserLauncher.TryOpen(url))
       {
           MessageBox.Show(
               $"无法打开默认浏览器，请手动访问：\n{url.AbsoluteUri}",
               "PitWall 控制台",
               MessageBoxButtons.OK,
               MessageBoxIcon.Warning);
       }
   }

   private void OpenConnectionSettings()
   {
       var url = _runtime.Snapshot.Url;
       if (url is not null)
       {
           BrowserLauncher.TryOpen(new Uri(url, "settings?section=connection"));
       }
   }

   private static string GameLabel(GameTitle game) => game switch
   {
       GameTitle.F1_25 => "F1 25",
       GameTitle.F1_24 => "F1 24",
       GameTitle.F1_23 => "F1 23",
       _ => game.ToString(),
   };

   private void OnConsoleClosing(object? sender, FormClosingEventArgs e)
   {
       if (_allowClose)
       {
           _poll.Stop();
           _poll.Dispose();
           DisposeTray();
           _runtime.Changed -= OnRuntimeChanged;
           _runtime.ExitRequested -= OnRuntimeExitRequested;
           return;
       }

       var state = _runtime.Snapshot.State;
       if (state is PitWallServiceState.Running or PitWallServiceState.Starting or PitWallServiceState.Restarting)
       {
           e.Cancel = true;
           Hide();
           return;
       }

       _allowClose = true;
       _poll.Stop();
       _poll.Dispose();
       DisposeTray();
       _runtime.Changed -= OnRuntimeChanged;
       _runtime.ExitRequested -= OnRuntimeExitRequested;
   }
}
