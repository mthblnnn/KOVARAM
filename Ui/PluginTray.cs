using System.ComponentModel;
using System.Diagnostics;
using Kovaram.Memory;
using Kovaram.Ui.Widgets;
using Kovaram.Update;

namespace Kovaram.Ui;

internal sealed class PluginTray : ApplicationContext
{
    private readonly Control _dispatcher = new();
    private readonly CancellationTokenSource _cancellation = new();
    private readonly EventWaitHandle _stop;
    private readonly EventWaitHandle _ready;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu;
    private readonly Icon? _icon;
    private readonly RegisteredWaitHandle _stopRegistration;
    private readonly Task _worker;
    private bool _disposed;

    public PluginTray(EventWaitHandle stop, EventWaitHandle optimize, EventWaitHandle ready)
    {
        _stop = stop;
        _ready = ready;
        _ = _dispatcher.Handle;
        _icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        _menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer() };
        var state = _menu.Items.Add(L.T("KOVARAM · Plugin actif", "KOVARAM · Plugin active"));
        state.Enabled = false;
        _menu.Items.Add(new ToolStripSeparator());
        var open = _menu.Items.Add(L.T("Ouvrir KOVARAM", "Open KOVARAM"), null, (_, _) => OpenDashboard());
        var memoryTools = new ToolStripMenuItem("Memory tools");
        memoryTools.DropDownItems.AddRange(MemoryToolsMenu.CreateItems(kind =>
        {
            OpenDashboard((int)kind + 1);
            return Task.CompletedTask;
        }));
        _menu.Items.Add("Run full cleanup", null, (_, _) => OpenDashboard(0));
        _menu.Items.Add(memoryTools);
        _menu.Items.Add(L.T("Vérifier les mises à jour", "Check for updates"), null, (_, _) => _ = CheckNow());
        _menu.Items.Add(L.T("Arrêter le plugin", "Stop the plugin"), null, (_, _) => stop.Set());

        foreach (string resource in new[] { "CPU", "GPU" })
        {
            var item = new ToolStripMenuItem(resource + " scheduling");
            item.Click += (_, _) => ResourceOptions.Toggle(resource);
            _menu.Opening += (_, _) => item.Checked = ResourceOptions.On(resource);
            _menu.Items.Add(item);
        }

        _tray = new NotifyIcon
        {
            Icon = _icon ?? SystemIcons.Application,
            ContextMenuStrip = _menu,
            Text = L.T("KOVARAM · Plugin actif", "KOVARAM · Plugin active"),
            Visible = true,
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) open.PerformClick();
        };
        _stopRegistration = ThreadPool.RegisterWaitForSingleObject(stop, (_, _) => _cancellation.Cancel(),
            null, Timeout.Infinite, executeOnlyOnce: true);
        _worker = Task.Factory.StartNew(() =>
        {
            try
            {
                Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
                Agent.Watch(stop, optimize, Report, _cancellation.Token);
            }
            finally
            {
                _ready.Reset();
                Post(ExitThread);
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        _ready.Set();
        _ = CheckUpdates(_cancellation.Token);
    }

    /// <summary>Vérification demandée depuis la zone de notification.</summary>
    private async Task CheckNow()
    {
        try
        {
            var release = await ReleaseFeed.LatestAsync(true, _cancellation.Token);
            if (release is null)
                _tray.ShowBalloonTip(2600, "KOVARAM", L.T("Impossible de joindre GitHub.", "Could not reach GitHub."),
                    ToolTipIcon.Warning);
            else if (release.Version > AppInfo.Current)
            {
                _tray.ShowBalloonTip(2600, "KOVARAM",
                    L.T($"La version {release.VersionText} est disponible.", $"Version {release.VersionText} is available."),
                    ToolTipIcon.Info);
                OpenDashboard();
            }
            else
                _tray.ShowBalloonTip(2200, "KOVARAM", L.T("KOVARAM est à jour.", "KOVARAM is up to date."),
                    ToolTipIcon.Info);
        }
        catch (OperationCanceledException) { }
    }

    private async Task CheckUpdates(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var release = await ReleaseFeed.LatestAsync(false, token);
                if (release is not null && release.Version > AppInfo.Current)
                {
                    var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kovaram");
                    Directory.CreateDirectory(folder);
                    var marker = Path.Combine(folder, "announced.txt");
                    if (!File.Exists(marker) || File.ReadAllText(marker) != release.Tag)
                    {
                        token.ThrowIfCancellationRequested();
                        OpenDashboard();
                        File.WriteAllText(marker, release.Tag);
                    }
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // une erreur d’écriture ne doit pas arrêter définitivement les vérifications
            }
            try { await Task.Delay(TimeSpan.FromHours(6), token); }
            catch (OperationCanceledException) { return; }
        }
    }

    private void OpenDashboard(int? cleanup = null)
    {
        try
        {
            var start = new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true };
            if (cleanup.HasValue)
            {
                start.ArgumentList.Add(Ui.MainForm.ShowCleanupSwitch);
                start.ArgumentList.Add(cleanup.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            Process.Start(start)?.Dispose();
        }
        catch (Win32Exception ex) { _tray.ShowBalloonTip(2200, "KOVARAM", ex.Message, ToolTipIcon.Error); }
    }

    private void Report(string message, bool manual)
    {
        Agent.Record(message);
        if (manual) Post(() => _tray.ShowBalloonTip(2200, "KOVARAM", message, ToolTipIcon.Info));
    }

    private void Post(Action action)
    {
        try { _dispatcher.BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _ready.Reset();
            _tray.Visible = false;
            _stop.Set();
            _cancellation.Cancel();
            try { _worker.GetAwaiter().GetResult(); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // l’arrêt doit libérer la zone de notification même si le worker échoue
            }
            using var unregistered = new ManualResetEvent(false);
            if (_stopRegistration.Unregister(unregistered)) unregistered.WaitOne();
            _tray.Dispose();
            _menu.Dispose();
            _icon?.Dispose();
            _dispatcher.Dispose();
            _cancellation.Dispose();
        }
        base.Dispose(disposing);
    }
}
