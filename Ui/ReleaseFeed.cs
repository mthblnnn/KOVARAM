using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Windows.Forms.Automation;
using Kovaram.Update;

namespace Kovaram.Ui;

public sealed partial class MainForm
{
    private sealed record ReleaseNote(string Version, string Date, string Title, string Summary, string Details);

    private static readonly Rectangle NotesPanel = new(68, 128, 526, 280);
    private static readonly Color NotesBackground = Color.FromArgb(20, 17, 35);
    private static readonly Color Lavender = Color.FromArgb(200, 185, 251);
    private readonly List<ReleaseNote> _releases =
    [
        new(AppInfo.CurrentText, DateTime.Now.ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture),
            "Reliable updates",
            "KOVARAM always runs the newest copy and never falls back to an older one.",
            "The plugin is synced with the newest installed version. A published update is detected, checked and installed, and an older executable can no longer replace a newer one."),
    ];

    private readonly ToolTip _buttonTips = new();
    private readonly KovaButton _notesButton = new(false, Glyph.History) { Text = "History", Visible = false };
    private readonly KovaButton _updateButton = new(true, Glyph.Download) { Text = "Update available", Visible = false };
    private readonly KovaButton _previousNote = new(false, Glyph.Previous) { AccessibleName = "Previous release note", Visible = false };
    private readonly KovaButton _nextNote = new(false, Glyph.Next) { AccessibleName = "Next release note", Visible = false };
    private int _releaseIndex;
    private bool _showHistory;
    private bool _updating;
    private bool _instanceListening;
    private ReleaseInfo? _latestRelease;
    private readonly RichTextBox _notes = new()
    {
        AccessibleName = "Release history",
        ReadOnly = true, Visible = false, BorderStyle = BorderStyle.None, BackColor = NotesBackground,
        ForeColor = Color.FromArgb(214, 208, 231), ScrollBars = RichTextBoxScrollBars.Vertical, DetectUrls = false,
    };

    private readonly KovaButton _cpu = new(false, Glyph.Cpu);
    private readonly KovaButton _gpu = new(false, Glyph.Gpu);

    private void SyncOptions()
    {
        _cpu.Visible = _gpu.Visible = _ready;
        _cpu.Selected = Memory.ResourceOptions.On("CPU");
        _gpu.Selected = Memory.ResourceOptions.On("GPU");
        _cpu.Text = _cpu.Selected ? "CPU scheduling · On" : "CPU scheduling · Off";
        _gpu.Text = _gpu.Selected ? "GPU scheduling · On" : "GPU scheduling · Off";
    }

    private void SetupReleases()
    {
        _cpu.Click += (_, _) => { Memory.ResourceOptions.Toggle("CPU"); SyncOptions(); };
        _gpu.Click += (_, _) => { Memory.ResourceOptions.Toggle("GPU"); SyncOptions(); };
        Controls.AddRange([_previousNote, _nextNote, _notesButton, _notes, _cpu, _gpu, _updateButton]);
        _notes.HandleCreated += (_, _) => UiTheme.ApplyDarkScrollbars(_notes);
        _previousNote.Click += (_, _) => MoveRelease(-1);
        _nextNote.Click += (_, _) => MoveRelease(1);
        _notesButton.Click += (_, _) =>
        {
            if (_cleanup is { Running: false })
            {
                _cleanup = null;
                ShowReleaseControls();
                return;
            }
            _showHistory = !_showHistory;
            if (_showHistory) FillReleaseHistory();
            ShowReleaseControls();
        };
        _updateButton.Click += async (_, _) => await UpdateNow();
        _buttonTips.SetToolTip(_previousNote, _previousNote.AccessibleName);
        _buttonTips.SetToolTip(_nextNote, _nextNote.AccessibleName);
        _buttonTips.SetToolTip(_cpu, "Toggle CPU scheduling for background helpers");
        _buttonTips.SetToolTip(_gpu, "Toggle GPU scheduling for background helpers");
    }

    /// <summary>
    /// Télécharge la publication affichée puis laisse l’installeur détaché remplacer
    /// l’exécutable et redémarrer KOVARAM. La mise en page ne change pas.
    /// </summary>
    private async Task UpdateNow()
    {
        if (_updating) return;
        string? ready = UpdateService.ReadyUpdate();
        if (_latestRelease is not { } release || release.Version <= AppInfo.Current)
        {
            if (ready is not null) OfferRestart(ready);
            else OpenReleases();
            return;
        }

        _updating = true;
        SetUpdateText("Downloading…", L.T("Téléchargement de la mise à jour.", "Downloading the update."));
        try
        {
            var progress = new Progress<double>(value =>
            {
                if (IsDisposed || _updateButton.IsDisposed) return;
                SetUpdateText(value < 0 ? "Downloading…" : $"Downloading {value * 100:0}%");
            });
            string staged = await UpdateService.DownloadAsync(release, progress, CancellationToken.None);
            if (IsDisposed) return;
            SetUpdateText("Restart to update",
                L.T("Mise à jour prête. Redémarrez pour l'installer.", "Update ready. Restart to install it."));
            _feedback = L.T($"Version {release.VersionText} prête.", $"Version {release.VersionText} is ready.");
            Invalidate();
            OfferRestart(staged);
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _feedback = ex.Message;
            SetUpdateText("Update available", L.T("La mise à jour a échoué.", "The update failed."));
        }
        finally
        {
            _updating = false;
            if (!IsDisposed) Invalidate();
        }
    }

    /// <summary>Change le libellé du bouton et annonce le nouvel état aux lecteurs d’écran.</summary>
    private void SetUpdateText(string text, string? announcement = null)
    {
        if (IsDisposed || _updateButton.IsDisposed) return;
        _updateButton.Text = text;
        if (announcement is not null)
        {
            _accessibleStatus.Text = announcement;
            try
            {
                _accessibleStatus.AccessibilityObject.RaiseAutomationNotification(
                    AutomationNotificationKind.ActionCompleted,
                    AutomationNotificationProcessing.ImportantMostRecent, announcement);
            }
            catch (InvalidOperationException)
            {
                // l’annonce est un confort, pas une exigence
            }
            catch (NotSupportedException)
            {
                // ancien lecteur d’écran
            }
        }
        Invalidate();
    }

    private void OfferRestart(string staged)
    {
        Version version = AppInfo.FromFile(staged);
        var answer = MessageBox.Show(this,
            L.T($"Installer KOVARAM {AppInfo.Text(version)} et redémarrer maintenant ?",
                $"Install KOVARAM {AppInfo.Text(version)} and restart now?"),
            "KOVARAM", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer == DialogResult.Yes)
            UpdateService.ApplyAndRestart(staged);
    }

    private void OpenReleases()
    {
        try { Process.Start(new ProcessStartInfo(AppInfo.ReleasesUrl) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception ex) { _feedback = ex.Message; Invalidate(); }
    }

    private void ShowReleaseControls()
    {
        _notesButton.Visible = _ready && _cleanup?.Running != true;
        _notes.Visible = _ready && _showHistory && _cleanup is null;
        _previousNote.Visible = _nextNote.Visible = _ready && !_showHistory && _cleanup is null;
        _notesButton.Text = _cleanup is not null ? "Release notes" : _showHistory ? "Back to notes" : "History";
        _notesButton.IconGlyph = _showHistory ? Glyph.Previous : Glyph.History;
        PlaceControls();
        Invalidate(Rectangle.Ceiling(ToClient(NotesPanel)));
    }

    private void MoveRelease(int offset)
    {
        _releaseIndex = (_releaseIndex + offset + _releases.Count) % _releases.Count;
        _notesButton.AccessibleDescription = _releases[_releaseIndex].Title;
        Invalidate(Rectangle.Ceiling(ToClient(NotesPanel)));
    }

    private void FillReleaseHistory()
    {
        using var heading = new Font("Segoe UI", Math.Max(12, 16 * ScaleFactor), FontStyle.Bold, GraphicsUnit.Pixel);
        using var body = new Font("Segoe UI", Math.Max(11, 14 * ScaleFactor), FontStyle.Regular, GraphicsUnit.Pixel);
        _notes.SuspendLayout();
        _notes.Clear();
        foreach (var note in _releases)
        {
            _notes.SelectionFont = heading;
            _notes.SelectionColor = Lavender;
            _notes.AppendText($"v{note.Version}  ·  {note.Date}\n");
            _notes.SelectionFont = body;
            _notes.SelectionColor = _notes.ForeColor;
            _notes.AppendText($"{note.Details}\n\n");
        }
        _notes.Select(0, 0);
        _notes.ScrollToCaret();
        _notes.ResumeLayout();
    }

    private static void PaintNotesSurface(Graphics g)
    {
        using var panel = UiTheme.RoundedRect(NotesPanel, 23);
        using var fill = new SolidBrush(NotesBackground);
        using var edge = new Pen(Color.FromArgb(75, 135, 111, 201));
        g.FillPath(fill, panel);
        g.DrawPath(edge, panel);
    }

    private void PaintReleaseNotes(Graphics g)
    {
        PaintNotesSurface(g);
        DrawGlyph(g, Glyph.History, new RectangleF(92, 152, 20, 20), Lavender);
        Write(g, _showHistory ? "Release history" : "Release notes", 18, FontStyle.Bold, Ink, 123, 149);
        using (var rule = new Pen(Color.FromArgb(36, Lavender)))
            g.DrawLine(rule, 91, 344, 571, 344);
        if (_showHistory) return;

        var note = _releases[_releaseIndex];
        Write(g, $"v{note.Version}   /   {note.Date}", 13, FontStyle.Bold, Lavender, 91, 192);
        Write(g, note.Title, 29, FontStyle.Bold, Ink, 89, 217);
        using var body = new Font("Segoe UI", 16, FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(Color.FromArgb(207, 199, 222));
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisWord };
        g.DrawString(note.Summary, body, brush, new RectangleF(91, 266, 466, 67), format);

        for (int i = 0; i < _releases.Count; i++)
        {
            bool current = i == _releaseIndex;
            using var dot = new SolidBrush(current ? Lavender : Color.FromArgb(115, 100, 145));
            using var marker = UiTheme.RoundedRect(new Rectangle(93 + i * 22, 373, current ? 17 : 9, 5), 3);
            g.FillPath(dot, marker);
        }
    }

    private async Task LoadRelease()
    {
        var check = await UpdateService.CheckAsync(false, CancellationToken.None);
        if (IsDisposed) return;

        string? ready = UpdateService.ReadyUpdate();
        if (ready is not null)
        {
            _updateButton.Visible = true;
            _updateButton.Text = "Restart to update";
        }

        var release = check.Release;
        if (release is null || release.Version <= AppInfo.Current)
        {
            if (!check.Online) _feedback = check.Message;
            Invalidate();
            return;
        }
        _latestRelease = release;
        _updateButton.Visible = true;
        _updateButton.AccessibleDescription = L.T(
            $"Télécharge et installe la version {release.VersionText}.",
            $"Downloads and installs version {release.VersionText}.");
        if (ready is null) _updateButton.Text = "Update available";
        string version = release.VersionText;
        string date = release.Published.ToLocalTime().ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        string summary = release.Summary;
        _releases.Insert(0, new(version, date, "A new update is available",
            string.IsNullOrEmpty(summary) ? "Open GitHub to read about the latest version." : summary, release.Notes));
        if (_showHistory)
        {
            _releaseIndex++;
            FillReleaseHistory();
        }
        else MoveRelease(-_releaseIndex);

        var history = await ReleaseFeed.HistoryAsync(CancellationToken.None);
        if (IsDisposed) return;
        bool added = false;
        foreach (var entry in history)
        {
            if (entry.Version <= AppInfo.Current || _releases.Any(note => note.Version == entry.VersionText))
                continue;
            _releases.Add(new(entry.VersionText,
                entry.Published.ToLocalTime().ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture),
                entry.Name, entry.Summary, entry.Notes));
            added = true;
        }
        if (added && _showHistory) FillReleaseHistory();
    }
}
