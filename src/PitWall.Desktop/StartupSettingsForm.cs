using System.Net;
using System.Net.Sockets;
using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Desktop;

/// <summary>
/// Dark, pre-start configuration window. The web port is normally fixed once Kestrel binds,
/// so it is chosen before startup; the same validation applies when settings are updated later.
/// </summary>
internal sealed class StartupSettingsForm : Form
{
    internal static readonly Color Background = Color.FromArgb(7, 9, 11);
    internal static readonly Color Panel = Color.FromArgb(14, 20, 24);
    internal static readonly Color Field = Color.FromArgb(10, 14, 17);
    internal static readonly Color Border = Color.FromArgb(36, 49, 58);
    internal static readonly Color TextColor = Color.FromArgb(233, 240, 244);
    internal static readonly Color Muted = Color.FromArgb(129, 145, 157);
    internal static readonly Color Accent = Color.FromArgb(225, 6, 0);
    internal static readonly Color Cyan = Color.FromArgb(45, 212, 232);
    internal static readonly Color Amber = Color.FromArgb(245, 165, 36);

    private readonly PitWallSettings _current;
    private readonly NumericUpDown _webPort;
    private readonly NumericUpDown _telemetryPort;
    private readonly ComboBox _game;
    private readonly Label _gameHint;
    private readonly Label _errorLabel;

    public StartupSettingsForm(PitWallSettings current)
    {
        _current = current;
        Text = $"PitWall {DisclaimerCatalog.AppVersion} · 启动设置";
        ClientSize = new Size(520, 376);
        BackColor = Background;
        ForeColor = TextColor;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        HelpButton = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;

        var title = Label("PitWall 启动设置", 24, 16, 460, 38, 20f, FontStyle.Bold, TextColor);
        var hint = Label("配置服务后再启动；端口可手动修改。", 24, 56, 490, 22, 9.5f, FontStyle.Regular, Color.FromArgb(195, 206, 214));
        var rangeHint = Label("默认 TCP 8710 / UDP 20777（范围 1–65535）。", 24, 79, 490, 22, 9.5f, FontStyle.Regular, Muted);
        var gameLabel = Label("游戏", 24, 124, 200, 24, 10f, FontStyle.Regular, TextColor);
        _game = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            BackColor = Field,
            ForeColor = TextColor,
            Location = new Point(240, 120),
            Width = 240,
            AccessibleName = "游戏",
        };
        var support = TelemetrySupportCatalog.Default;
        _game.Items.AddRange(support.Games.Select(item => (object)support.DescribeOption(item.Game)).ToArray());
        _game.SelectedIndex = support.IndexOf(current.DefaultGame);
        _gameHint = Label(support.DescribeHint(current.DefaultGame), 24, 153, 490, 30, 8.5f, FontStyle.Regular, Amber);
        _game.SelectedIndexChanged += (_, _) =>
        {
            if (_game.SelectedIndex >= 0)
            {
                _gameHint.Text = support.DescribeHint(support.GameAt(_game.SelectedIndex));
            }
        };
        var webLabel = Label("网页访问端口（TCP）", 24, 187, 210, 24, 10f, FontStyle.Regular, TextColor);
        _webPort = PortInput(current.WebPort, 240, 183, "WebPort");
        var telemetryLabel = Label("游戏数据端口（UDP）", 24, 227, 210, 24, 10f, FontStyle.Regular, TextColor);
        _telemetryPort = PortInput(current.TelemetryPort, 240, 223, "TelemetryPort");
        _errorLabel = Label(string.Empty, 24, 262, 490, 42, 9f, FontStyle.Regular, Color.FromArgb(255, 128, 120));
        var start = DarkButton("保存并启动", new Point(256, 326), new Size(130, 34), true);
        start.Click += (_, _) => AcceptAndClose();
        var cancel = DarkButton("退出", new Point(398, 326), new Size(84, 34), false);
        cancel.DialogResult = DialogResult.Cancel;
        AcceptButton = start;
        CancelButton = cancel;
        Controls.AddRange(
        [
            title, hint, rangeHint, gameLabel, _game, _gameHint, webLabel, _webPort,
            telemetryLabel, _telemetryPort, _errorLabel, start, cancel,
        ]);
    }

    public PitWallSettings Settings { get; private set; } = null!;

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
        };

    private static NumericUpDown PortInput(int value, int left, int top, string accessibleName) => new()
    {
        Minimum = 1,
        Maximum = 65535,
        Value = Math.Clamp(value, 1, 65535),
        Location = new Point(left, top),
        Width = 156,
        BackColor = Field,
        ForeColor = TextColor,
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
            BackColor = primary ? Accent : Panel,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        button.FlatAppearance.BorderSize = primary ? 0 : 1;
        button.FlatAppearance.BorderColor = Border;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(255, 59, 48) : Color.FromArgb(23, 33, 40);
        return button;
    }

    private void AcceptAndClose()
    {
        var web = (int)_webPort.Value;
        var telemetry = (int)_telemetryPort.Value;
        var game = TelemetrySupportCatalog.Default.GameAt(_game.SelectedIndex);
        var changed = web != _current.WebPort ||
            telemetry != _current.TelemetryPort ||
            game != _current.DefaultGame;
        var next = _current with
        {
            Revision = changed ? _current.Revision + 1 : _current.Revision,
            WebPort = web,
            TelemetryPort = telemetry,
            DefaultGame = game,
        };
        try
        {
            SettingsValidator.ThrowIfInvalid(next);
        }
        catch (SettingsValidationException exception)
        {
            _errorLabel.Text = string.Join("；", exception.Errors.Select(error => error.Message));
            return;
        }

        if (!CanBindTcp(web))
        {
            _errorLabel.Text = $"网页端口 TCP {web} 当前无法绑定，请换一个空闲端口。";
            return;
        }

        if (!CanBindUdp(telemetry))
        {
            _errorLabel.Text = $"游戏数据端口 UDP {telemetry} 当前无法绑定，请换一个空闲端口。";
            return;
        }

        Settings = next;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static bool CanBindTcp(int port)
    {
        var listener = new TcpListener(IPAddress.Any, port);
        try
        {
            listener.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static bool CanBindUdp(int port)
    {
        using var client = new UdpClient(AddressFamily.InterNetwork);
        try
        {
            client.Client.Bind(new IPEndPoint(IPAddress.Any, port));
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
