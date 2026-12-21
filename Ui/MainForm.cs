using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Kovaram.Memory;
using Kovaram.Ui.Widgets;

namespace Kovaram.Ui;

public sealed partial class MainForm : Form
{
    public static readonly int ShowMessageId = RegisterWindowMessage("KOVARAM.ShowMainWindow.v1");
    internal static readonly int ShowCleanupMessageId = RegisterWindowMessage("KOVARAM.ShowCleanup.v1");
    internal const string ShowCleanupSwitch = "--show-cleanup";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);

    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 25 };
    private readonly Stopwatch _loadingTime = Stopwatch.StartNew();
    private readonly KovaButton _primary = new(primary: true);
    private readonly KovaButton _secondary = new(primary: false);
    private readonly KovaButton _tools = new(false, Glyph.History) { Text = "Memory tools" };
    private readonly Button _minimize = new KovaButton("−");
    private readonly Button _maximize = new KovaButton("□");
    private readonly Button _close = new KovaButton("×");
    private readonly UsageMonitor _usageMonitor = new();
    private readonly ContextMenuStrip _memoryTools = new()
        { Renderer = new ModernMenuRenderer(), ShowItemToolTips = true };
    private readonly Label _accessibleStatus = new() { Size = new Size(1, 1), Location = new Point(-2, -2) };
    private Pressure _pressure;
    private HardwareUsage _usage;
    private PluginStatus _plugin;
    private int _startupStage;
    private long _startupComplete;
    private bool _transitioning;
    private int _frame;
    private bool _ready;
    private bool _busy;
    private bool _refreshing;
    private string? _feedback;
    private int? _pendingCleanup;

    public MainForm() : this(null) { }

    internal MainForm(int? cleanupCode)
    {
        _pendingCleanup = cleanupCode;
        Text = "Optimize PC Usage | KovaRam";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1440, 900);
        Size = new Size(Math.Min(1380, area.Width - 36), Math.Min(860, area.Height - 28));
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        BackColor = CanvasColor;
        DoubleBuffered = true;
        ResizeRedraw = true;
        KeyPreview = true;

        _minimize.AccessibleName = L.T("Réduire", "Minimize");
        _maximize.AccessibleName = L.T("Agrandir ou restaurer", "Maximize or restore");
        _close.AccessibleName = L.T("Fermer KOVARAM", "Close KOVARAM");
        _minimize.Click += async (_, _) => await TransitionWindow(() => WindowState = FormWindowState.Minimized, hide: true);
        _maximize.Click += async (_, _) => await TransitionWindow(ToggleMaximize);
        _close.Click += async (_, _) => await TransitionWindow(Close, hide: true);
        _primary.Click += async (_, _) => await PrimaryAction();
        _secondary.Click += async (_, _) => await SecondaryAction();
        _memoryTools.Items.AddRange(MemoryToolsMenu.CreateItems(kind =>
            RunCleanup(kind)));
        _tools.Click += (_, _) => ShowMemoryTools(_tools);
        Controls.AddRange([_primary, _secondary, _tools, _minimize, _maximize, _close, _accessibleStatus]);
        SetupReleases();
        PlaceControls();
        UpdateButtons();

        _clock.Tick += async (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized) return;
            if (!_ready) Invalidate();
            else if (++_frame % (_cleanup?.Running == true ? 8 : 25) == 0) await RefreshStatus();
            else
            {
                Invalidate(Rectangle.Ceiling(ToClient(MarkArea)));
                if (_cleanup?.Running == true) Invalidate(Rectangle.Ceiling(ToClient(NotesPanel)));
            }
        };
        Shown += async (_, _) =>
        {
            _clock.Start();
            try
            {
                (_pressure, _usage) = await Task.Run(() => (Pressure.Measure(), _usageMonitor.Sample()));
                _startupStage = 1;
                _plugin = await Task.Run(() => Agent.Inspect(Agent.LegacyTaskExists()));
                _startupStage = 2;
            }
            catch (Exception ex) { _feedback = ex.Message; }
            await Task.Delay(Math.Max(0, 2500 - (int)_loadingTime.ElapsedMilliseconds));
            if (IsDisposed) return;
            _startupStage = 3;
            _startupComplete = Stopwatch.GetTimestamp();
            await Task.Delay(245);
            if (IsDisposed) return;
            if (IsDisposed) return;
            _ready = true;
            ShowReleaseControls();
            _ = LoadRelease();
            if (_plugin.Installed && _plugin.Legacy) _ = RunAction(Agent.Install);
            _clock.Interval = 40;
            UpdateButtons();
            Invalidate();
            if (_pendingCleanup is int pending)
            {
                _pendingCleanup = null;
                OpenCleanup(pending);
            }
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateCorners();
        if (!_instanceListening)
        {
            _instanceListening = true;
            InstanceBroker.Listen(this);
        }
    }

    private void UpdateCorners()
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
        var old = Region;
        using var shape = UiTheme.RoundedRect(ClientRectangle, CornerRadius);
        Region = WindowState == FormWindowState.Normal ? new Region(shape) : null;
        old?.Dispose();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateCorners();
        if (_close.Parent == this) PlaceControls();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || e.Y > 105 * ScaleFactor) return;
        if (e.Clicks == 2) _ = TransitionWindow(ToggleMaximize);
        else
        {
            ReleaseCapture();
            SendMessage(Handle, 0x00A1, 2, 0); // WM_NCLBUTTONDOWN, HTCAPTION
        }
    }

    private async Task TransitionWindow(Action action, bool hide = false)
    {
        if (_transitioning) return;
        _transitioning = true;
        try
        {
            await FadeWindow(hide ? .17 : .62, 135);
            if (IsDisposed) return;
            action();
            if (IsDisposed) return;
            if (hide) Opacity = 1;
            else await FadeWindow(1, 150);
        }
        finally { _transitioning = false; }
    }

    private async Task FadeWindow(double target, int milliseconds)
    {
        double initial = Opacity;
        var elapsed = Stopwatch.StartNew();
        while (!IsDisposed && elapsed.ElapsedMilliseconds < milliseconds)
        {
            double progress = elapsed.Elapsed.TotalMilliseconds / milliseconds;
            Opacity = initial + (target - initial) * (1 - Math.Pow(1 - progress, 3));
            await Task.Delay(15);
        }
        if (!IsDisposed) Opacity = target;
    }

    private void ToggleMaximize() => WindowState = WindowState == FormWindowState.Maximized
        ? FormWindowState.Normal : FormWindowState.Maximized;

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == ShowMessageId || message.Msg == ShowCleanupMessageId)
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (message.Msg == ShowCleanupMessageId) OpenCleanup(message.WParam.ToInt32());
            return;
        }
        base.WndProc(ref message);
    }

    private void OpenCleanup(int code)
    {
        if (code != 0 && !Enum.IsDefined((EmptyKind)(code - 1))) return;
        if (!_ready) _pendingCleanup = code;
        else _ = RunCleanup(code == 0 ? null : (EmptyKind)(code - 1));
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Space) && _ready && !_busy)
        {
            ShowMemoryTools(_tools);
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    private Task PrimaryAction()
    {
        if (_plugin.Legacy || !_plugin.Installed) return RunAction(Agent.Install);
        if (_plugin.Active)
        {
            return RunCleanup(null);
        }
        return RunAction(() =>
        {
            Agent.Start();
            return L.T("Surveillance automatique reprise.", "Automatic monitoring resumed.");
        });
    }

    private Task SecondaryAction()
    {
        if (!_plugin.Active || _plugin.Legacy)
        {
            return RunCleanup(null);
        }
        return RunAction(() =>
        {
            Agent.Stop();
            return L.T("Plugin arrêté jusqu’au prochain lancement ou à la prochaine session.",
                "Plugin stopped until restarted or until the next sign-in.");
        });
    }

    private void ShowMemoryTools(Control button)
    {
        if (!_busy) _memoryTools.Show(button, new Point(0, 0), ToolStripDropDownDirection.AboveRight);
    }

    private async Task RunAction(Func<string> action, bool memoryOperation = false)
    {
        if (_busy) return;
        _busy = true;
        _feedback = memoryOperation ? "Waiting for Windows to complete the memory command…"
            : L.T("Mise à jour du plugin…", "Updating the plugin…");
        UpdateButtons();
        Invalidate();
        try
        {
            _feedback = await Task.Run(action);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            _feedback = L.T("Autorisation Windows annulée. La mise à jour reste à faire.",
                "Windows authorization was cancelled. The update is still pending.");
        }
        catch (Exception ex) { _feedback = ex.Message; }
        finally
        {
            _busy = false;
            if (!IsDisposed) { UpdateButtons(); Invalidate(); }
            await RefreshStatus(refreshLegacy: !memoryOperation);
        }
    }

    private async Task RefreshStatus(bool refreshLegacy = false)
    {
        if (IsDisposed || _refreshing || (_busy && !refreshLegacy && _cleanup?.Running != true) ||
            WindowState == FormWindowState.Minimized) return;
        _refreshing = true;
        try
        {
            bool legacy = _plugin.Legacy;
            var liveCleanup = _cleanup is { Running: true, Baseline: not null } ? _cleanup : null;
            var sample = await Task.Run(() =>
            {
                bool oldTask = refreshLegacy ? Agent.LegacyTaskExists() : legacy;
                return (Pressure.Measure(), Agent.Inspect(oldTask), _usageMonitor.Sample(),
                    liveCleanup is null ? (CleanupSample?)null : CleanupSample.Read());
            });
            if (IsDisposed) return;
            (_pressure, _plugin, _usage, var cleanupSample) = sample;
            if (liveCleanup is { Running: true } && ReferenceEquals(liveCleanup, _cleanup) && cleanupSample.HasValue)
                liveCleanup.Current = cleanupSample;
            UpdateButtons();
            Invalidate();
        }
        catch (Exception ex)
        {
            if (!IsDisposed) { _feedback = ex.Message; UpdateButtons(); Invalidate(); }
        }
        finally { _refreshing = false; }
    }

    private string PluginLabel => _plugin.Legacy ? L.T("Plugin à mettre à jour", "Plugin update available")
        : _plugin.Active ? L.T("Plugin actif", "Plugin active")
        : _plugin.Installed ? L.T("Plugin arrêté", "Plugin stopped")
        : L.T("Plugin non installé", "Plugin not installed");

    private void UpdateButtons()
    {
        SyncOptions();
        _primary.Visible = _secondary.Visible = _tools.Visible = _ready;
        _primary.Enabled = _secondary.Enabled = _tools.Enabled = !_busy;
        _primary.Text = _plugin.Legacy ? L.T("Mettre à jour le plugin", "Update the plugin")
            : !_plugin.Installed ? L.T("Installer le plugin", "Install the plugin")
            : !_plugin.Active ? L.T("Démarrer le plugin", "Start the plugin")
            : "Run full cleanup";
        bool canStop = _plugin.Active && !_plugin.Legacy;
        _secondary.Text = canStop ? L.T("Arrêter le plugin", "Stop the plugin") : "Run full cleanup";
        _primary.IconGlyph = _plugin.Legacy || !_plugin.Installed ? Glyph.Download : _plugin.Active ? Glyph.Cache : Glyph.Play;
        _secondary.IconGlyph = canStop ? Glyph.Stop : Glyph.Cache;
        _accessibleStatus.Text = _ready
            ? $"{PluginLabel}. Memory pressure {_pressure.LevelName}. CPU {UsageLabel(_usage.Cpu)}. GPU {UsageLabel(_usage.Gpu)}. {_feedback ?? _plugin.LastActivity}"
            : L.T("Chargement de KOVARAM", "Loading KOVARAM");
        AcceptButton = _ready ? _primary : null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _clock.Dispose();
            _buttonTips.Dispose();
            _memoryTools.Dispose();
            _usageMonitor.Dispose();
            _letter.Dispose();
            Icon?.Dispose();
        }
        base.Dispose(disposing);
    }
}
