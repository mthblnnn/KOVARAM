using System.ComponentModel;
using System.Diagnostics;
using Kovaram.Interop;
using Kovaram.Memory;
using Kovaram.Ui.Widgets;

namespace Kovaram.Ui;

/// <summary>
/// Analyse détaillée de la mémoire physique : les sept vues de RAMMap (Use Counts,
/// processus, priorités, pages physiques, régions, fichiers). Ouverte depuis la page
/// principale par « Analyse détaillée… » ou par la ligne de commande.
/// </summary>
public sealed class AnalysisForm : Form
{
    private readonly FlatTabs _tabs;
    private readonly FlatTabs.TabPageHandle _physicalTab;
    private readonly FlatTabs.TabPageHandle _fileDetailsTab;
    private readonly PhysicalPagesView _physicalView;
    private readonly UseCountsView _useCountsView;
    private readonly ProcessesView _processesView;
    private readonly PrioritySummaryView _priorityView;
    private readonly PhysicalRangesView _rangesView;
    private readonly FileSummaryView _fileSummaryView;
    private readonly FileDetailsView _fileDetailsView;
    private readonly Panel _banner;
    private readonly Label _bannerText;
    private readonly ModernButton _elevateButton;
    private readonly ModernButton _demoButton;
    private readonly StatusPanel _status;
    private ToolStripMenuItem _refreshItem = null!;
    private ToolStripMenuItem _openItem = null!;
    private ToolStripMenuItem _saveItem = null!;
    private ToolStripMenuItem _exportItem = null!;
    private ToolStripMenuItem _demoItem = null!;

    private Snapshot? _snapshot;
    private bool _busy;
    private bool _demo;
    private bool _physicalDirty = true;
    private bool _fileDetailsDirty = true;
    private bool _snapshotStale = true;

    public AnalysisForm(bool demo = false, Snapshot? loaded = null, int initialTab = 0)
    {
        _demo = demo || loaded?.Pfn?.IsDemo == true;

        Text = L.T("KOVARAM — analyse de la mémoire physique", "KOVARAM — physical memory analysis");
        StartPosition = FormStartPosition.CenterParent;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        var workArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        Size = new Size(
            Math.Min(1340, Math.Max(1000, workArea.Width - 120)),
            Math.Min(920, Math.Max(640, workArea.Height - 100)));
        MinimumSize = new Size(1000, 640);
        BackColor = UiTheme.WindowBack;
        ForeColor = UiTheme.Text;
        Font = UiTheme.BaseFont;
        KeyPreview = true;

        // ---------------- Vues ----------------
        _useCountsView = new UseCountsView();
        _processesView = new ProcessesView();
        _priorityView = new PrioritySummaryView();
        _physicalView = new PhysicalPagesView();
        _rangesView = new PhysicalRangesView();
        _fileSummaryView = new FileSummaryView();
        _fileDetailsView = new FileDetailsView();

        _tabs = new FlatTabs { Dock = DockStyle.Fill, BackColor = UiTheme.Surface };
        _tabs.AddPage("Use Counts", _useCountsView);
        _tabs.AddPage(L.T("Processus", "Processes"), _processesView);
        _tabs.AddPage("Priority Summary", _priorityView);
        _physicalTab = _tabs.AddPage("Physical Pages", _physicalView);
        _tabs.AddPage("Physical Ranges", _rangesView);
        _tabs.AddPage("File Summary", _fileSummaryView);
        _fileDetailsTab = _tabs.AddPage("File Details", _fileDetailsView);
        _tabs.SelectedIndex = Math.Clamp(initialTab, 0, _tabs.TabCount - 1);
        _tabs.SelectedIndexChanged += OnTabChanged;

        _fileSummaryView.FileActivated += (key, name) =>
        {
            if (_snapshot is null)
                return;
            _fileDetailsDirty = false;
            _tabs.SelectedIndex = _fileDetailsTab.Index;
            ShowSafely(() => _fileDetailsView.Show(_snapshot, key, name));
        };

        // ---------------- Bannière ----------------
        _bannerText = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = UiTheme.Warning,
            Font = UiTheme.BaseFont,
            Margin = new Padding(0, 0, 8, 0),
        };
        _elevateButton = new ModernButton
        {
            Text = L.T("Relancer en administrateur", "Restart as administrator"),
            Variant = ButtonVariant.Primary,
            Height = 28,
            AutoSize = true,
            Margin = new Padding(4, 0, 4, 0),
        };
        _elevateButton.Click += (_, _) => RelaunchElevated();
        _demoButton = new ModernButton
        {
            Text = L.T("Voir la démonstration", "Show demo"),
            Variant = ButtonVariant.Secondary,
            Height = 28,
            AutoSize = true,
            Margin = new Padding(4, 0, 0, 0),
        };
        _demoButton.Click += (_, _) => SetDemo(true);

        var bannerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            AutoSize = true,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        bannerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bannerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bannerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bannerLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        bannerLayout.Controls.Add(_bannerText, 0, 0);
        bannerLayout.Controls.Add(_elevateButton, 1, 0);
        bannerLayout.Controls.Add(_demoButton, 2, 0);

        _banner = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.BannerLimited,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Visible = false,
            Margin = new Padding(0),
            Padding = new Padding(14, 6, 14, 6),
        };
        _banner.Controls.Add(bannerLayout);

        // ---------------- Barre d'état ----------------
        _status = new StatusPanel { Dock = DockStyle.Fill, Margin = new Padding(0) };

        // ---------------- Assemblage ----------------
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = UiTheme.WindowBack,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(BuildMenu(), 0, 0);
        root.Controls.Add(_banner, 0, 1);
        root.Controls.Add(_tabs, 0, 2);
        root.Controls.Add(_status, 0, 3);
        Controls.Add(root);

        KeyDown += OnFormKeyDown;
        Shown += (_, _) => UiTheme.ApplyDarkTitleBar(this);

        if (loaded is not null)
        {
            _snapshot = loaded;
            _snapshotStale = false;
            UpdateViews(loaded);
            UpdateBanner(loaded);
            UpdateStatus(loaded);
            _saveItem.Enabled = _exportItem.Enabled = true;
        }
        else
        {
            // L'analyse est la raison d'être de cette fenêtre : on lit les données à l'ouverture.
            Shown += (_, _) => _ = RefreshDataAsync();
        }
    }

    private MenuStrip BuildMenu()
    {
        _refreshItem = new ToolStripMenuItem(L.T("&Actualiser l'analyse", "&Refresh analysis"), null, async (_, _) => await RefreshDataAsync())
        {
            ShortcutKeys = Keys.F5,
        };
        _openItem = new ToolStripMenuItem(L.T("&Ouvrir un instantané…", "&Open snapshot…"), null, (_, _) => OpenSnapshot())
        {
            ShortcutKeys = Keys.Control | Keys.O,
        };
        _saveItem = new ToolStripMenuItem(L.T("&Enregistrer un instantané…", "&Save snapshot…"), null, (_, _) => SaveSnapshot())
        {
            ShortcutKeys = Keys.Control | Keys.S,
            Enabled = false,
        };
        _exportItem = new ToolStripMenuItem(L.T("Exporter un résumé &XML…", "Export &XML summary…"), null, (_, _) => SaveXml())
        {
            ShortcutKeys = Keys.Control | Keys.E,
            Enabled = false,
        };
        var closeItem = new ToolStripMenuItem(L.T("&Fermer", "&Close"), null, (_, _) => Close());
        var fileMenu = new ToolStripMenuItem(L.T("&Fichier", "&File"));
        fileMenu.DropDownItems.AddRange(new ToolStripItem[]
        {
            _refreshItem, _openItem, _saveItem, _exportItem, new ToolStripSeparator(), closeItem,
        });

        _demoItem = new ToolStripMenuItem(L.T("&Données de démonstration", "&Demo data"), null, (_, _) => SetDemo(!_demo))
        {
            Checked = _demo,
        };
        var elevateItem = new ToolStripMenuItem(L.T("Relancer en &administrateur", "Restart as &administrator"), null, (_, _) => RelaunchElevated())
        {
            Enabled = !Nt.IsElevated,
        };
        var viewMenu = new ToolStripMenuItem(L.T("&Affichage", "&View"));
        viewMenu.DropDownItems.AddRange(new ToolStripItem[] { _demoItem, new ToolStripSeparator(), elevateItem });

        var helpItem = new ToolStripMenuItem(L.T("&Aide", "&Help"), null, (_, _) => ShowHelp())
        {
            ShortcutKeys = Keys.F1,
        };
        var helpMenu = new ToolStripMenuItem("&?");
        helpMenu.DropDownItems.Add(helpItem);

        var menu = new MenuStrip
        {
            Font = UiTheme.BaseFont,
            BackColor = UiTheme.Surface,
            ForeColor = UiTheme.TextStrong,
            Renderer = new ModernMenuRenderer(),
            AutoSize = true,
            Dock = DockStyle.Top,
            Margin = new Padding(0),
            Padding = new Padding(4, 2, 0, 2),
        };
        menu.Items.AddRange(new ToolStripItem[] { fileMenu, viewMenu, helpMenu });
        return menu;
    }

    // ------------------------------------------------------------------ analyse

    private async Task RefreshDataAsync()
    {
        if (_busy)
            return;

        _busy = true;
        _refreshItem.Enabled = false;
        _openItem.Enabled = false;
        _saveItem.Enabled = false;
        _exportItem.Enabled = false;
        _status.InfoText = _demo
            ? L.T("Construction des données de démonstration…", "Building demo data…")
            : L.T("Lecture de la mémoire…", "Reading memory…");
        _status.InfoColor = UiTheme.Muted;
        _physicalDirty = true;
        _fileDetailsDirty = true;

        try
        {
            bool demo = _demo;
            var progress = new Progress<string>(text =>
            {
                if (!IsDisposed) _status.InfoText = text;
            });

            var snapshot = await Task.Run(() => demo ? Snapshot.CreateDemo() : Snapshot.Capture(progress));
            if (IsDisposed)
            {
                snapshot.Dispose();
                return;
            }

            var previous = _snapshot;
            _snapshot = snapshot;
            _snapshotStale = false;
            UpdateViews(snapshot);
            UpdateBanner(snapshot);
            UpdateStatus(snapshot);
            previous?.Dispose();
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                MessageBox.Show(this,
                    L.T("La lecture de la mémoire a échoué.\n\n", "Reading memory failed.\n\n") + ex.Message,
                    "KOVARAM", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            _busy = false;
            if (!IsDisposed)
            {
                _refreshItem.Enabled = true;
                _openItem.Enabled = true;
                _saveItem.Enabled = _snapshot is not null;
                _exportItem.Enabled = _snapshot is not null;
            }
        }
    }

    private void UpdateViews(Snapshot snapshot)
    {
        ShowSafely(() => _useCountsView.Show(snapshot));
        ShowSafely(() => _processesView.Show(snapshot));
        ShowSafely(() => _priorityView.Show(snapshot));
        ShowSafely(() => _rangesView.Show(snapshot));
        ShowSafely(() => _fileSummaryView.Show(snapshot));

        if (_tabs.SelectedIndex == _physicalTab.Index)
        {
            ShowSafely(() => _physicalView.Show(snapshot));
            _physicalDirty = false;
        }

        if (_tabs.SelectedIndex == _fileDetailsTab.Index)
        {
            ShowSafely(() => _fileDetailsView.Show(snapshot));
            _fileDetailsDirty = false;
        }
    }

    private static void ShowSafely(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private void UpdateBanner(Snapshot snapshot)
    {
        if (_demo)
        {
            _banner.BackColor = UiTheme.BannerDemo;
            _bannerText.ForeColor = UiTheme.Info;
            _bannerText.Text = L.T(
                "Données de démonstration : la carte, les pages et les fichiers sont synthétiques.",
                "Demo data: the map, pages and files are synthetic.");
            _elevateButton.Visible = false;
            _demoButton.Visible = false;
            _banner.Visible = true;
            return;
        }

        if (!snapshot.Elevated)
        {
            _banner.BackColor = UiTheme.BannerLimited;
            _bannerText.ForeColor = UiTheme.Warning;
            _bannerText.Text = L.T(
                "Mode limité : l'analyse PFN et les fichiers demandent l'administrateur.",
                "Limited mode: PFN and file analysis need administrator.");
            _elevateButton.Visible = !Nt.IsElevated;
            _demoButton.Visible = true;
            _banner.Visible = true;
            return;
        }

        if (snapshot.Pfn is null)
        {
            _banner.BackColor = UiTheme.BannerError;
            _bannerText.ForeColor = UiTheme.Danger;
            _bannerText.Text = L.T("La lecture de la base PFN a échoué : ", "Reading the PFN database failed: ") +
                               (snapshot.PfnError ?? L.T("cause inconnue", "unknown cause"));
            _elevateButton.Visible = false;
            _demoButton.Visible = true;
            _banner.Visible = true;
            return;
        }

        _banner.Visible = false;
    }

    private void UpdateStatus(Snapshot snapshot)
    {
        if (_demo)
        {
            _status.StateText = L.T("Démonstration", "Demo");
            _status.StateColor = UiTheme.Info;
        }
        else if (Nt.IsElevated)
        {
            _status.StateText = L.T("Administrateur", "Administrator");
            _status.StateColor = UiTheme.Success;
        }
        else
        {
            _status.StateText = L.T("Mode limité", "Limited mode");
            _status.StateColor = UiTheme.Warning;
        }

        var mem = snapshot.MemoryStatus;
        string physics = mem.Valid
            ? L.T($"Physique : {Nt.FormatBytes(mem.TotalPhys)}", $"Physical: {Nt.FormatBytes(mem.TotalPhys)}")
            : L.T("Physique : inconnu", "Physical: unknown");
        string processes = L.T($" · processus : {snapshot.Processes.Count:N0}", $" · processes: {snapshot.Processes.Count:N0}");
        string pages = snapshot.Pfn is not null ? L.T($" · pages PFN : {snapshot.Pfn.Count:N0}", $" · PFN pages: {snapshot.Pfn.Count:N0}") : "";
        string origin = snapshot.LoadedFromFile ? L.T(" · instantané chargé", " · snapshot loaded") : "";
        string when = L.T($" · analysé à {snapshot.CapturedAt:HH:mm:ss}", $" · analyzed at {snapshot.CapturedAt:HH:mm:ss}");
        _status.InfoText = physics + processes + pages + origin + when;
        _status.InfoColor = UiTheme.Muted;
    }

    private void OnTabChanged(object? sender, EventArgs e)
    {
        if (_snapshot is null || _snapshotStale)
        {
            _ = RefreshDataAsync();
            return;
        }

        if (_tabs.SelectedIndex == _physicalTab.Index && _physicalDirty)
        {
            ShowSafely(() => _physicalView.Show(_snapshot));
            _physicalDirty = false;
        }
        else if (_tabs.SelectedIndex == _fileDetailsTab.Index && _fileDetailsDirty)
        {
            ShowSafely(() => _fileDetailsView.Show(_snapshot));
            _fileDetailsDirty = false;
        }
    }

    private void OnFormKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.Tab)
        {
            int count = _tabs.TabCount;
            if (count == 0) return;
            int next = (_tabs.SelectedIndex + (e.Shift ? -1 : 1) + count) % count;
            _tabs.SelectedIndex = next;
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    private void SetDemo(bool demo)
    {
        _demo = demo;
        _demoItem.Checked = demo;
        if (!_busy)
            _ = RefreshDataAsync();
    }

    private void RelaunchElevated()
    {
        try
        {
            var start = new ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Environment.CurrentDirectory,
                Arguments = (_demo ? "-demo " : "") + "-elevated-restart",
            };
            Process.Start(start);
            Close();
        }
        catch (Win32Exception)
        {
            // L'utilisateur a refusé l'élévation : on reste en mode limité.
            _status.InfoText = L.T("Élévation annulée : KOVARAM reste en mode limité.", "Elevation cancelled: KOVARAM stays in limited mode.");
            _status.InfoColor = UiTheme.Warning;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, L.T("Impossible de relancer : ", "Cannot restart: ") + ex.Message, "KOVARAM",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // ------------------------------------------------------------------ fichiers

    private void OpenSnapshot()
    {
        if (_busy)
            return;

        using var dialog = new OpenFileDialog
        {
            Title = L.T("Ouvrir un instantané KOVARAM", "Open a KOVARAM snapshot"),
            Filter = L.T("Instantané KOVARAM (*.rmap)|*.rmap|Tous les fichiers (*.*)|*.*", "KOVARAM snapshot (*.rmap)|*.rmap|All files (*.*)|*.*"),
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            var loaded = SnapshotFile.Load(dialog.FileName);
            var previous = _snapshot;
            _snapshot = loaded;
            _snapshotStale = false;
            _demo = loaded.Pfn?.IsDemo == true;
            _demoItem.Checked = _demo;
            UpdateViews(loaded);
            UpdateBanner(loaded);
            UpdateStatus(loaded);
            previous?.Dispose();
            _saveItem.Enabled = _exportItem.Enabled = true;
            _status.InfoText = L.T("Instantané chargé : ", "Snapshot loaded: ") + Path.GetFileName(dialog.FileName);
            _status.InfoColor = UiTheme.Success;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, L.T("L'ouverture a échoué.\n\n", "Opening failed.\n\n") + ex.Message, "KOVARAM",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SaveSnapshot()
    {
        if (_snapshot is null)
            return;

        using var dialog = new SaveFileDialog
        {
            Title = L.T("Enregistrer l'instantané", "Save snapshot"),
            Filter = L.T("Instantané KOVARAM (*.rmap)|*.rmap", "KOVARAM snapshot (*.rmap)|*.rmap"),
            FileName = $"kovaram-{DateTime.Now:yyyyMMdd-HHmmss}.rmap",
            AddExtension = true,
            DefaultExt = "rmap",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            Cursor = Cursors.WaitCursor;
            SnapshotFile.Save(_snapshot, dialog.FileName);
            Cursor = Cursors.Default;
            _status.InfoText = L.T("Instantané enregistré : ", "Snapshot saved: ") + dialog.FileName;
            _status.InfoColor = UiTheme.Success;
        }
        catch (Exception ex)
        {
            Cursor = Cursors.Default;
            MessageBox.Show(this, L.T("L'enregistrement a échoué.\n\n", "Saving failed.\n\n") + ex.Message, "KOVARAM",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SaveXml()
    {
        if (_snapshot is null)
            return;

        using var dialog = new SaveFileDialog
        {
            Title = L.T("Exporter le résumé XML", "Export XML summary"),
            Filter = L.T("Résumé XML (*.xml)|*.xml|Tous les fichiers (*.*)|*.*", "XML summary (*.xml)|*.xml|All files (*.*)|*.*"),
            FileName = $"kovaram-{DateTime.Now:yyyyMMdd-HHmmss}.xml",
            AddExtension = true,
            DefaultExt = "xml",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            SnapshotExporter.Save(_snapshot, dialog.FileName);
            _status.InfoText = L.T("Résumé XML enregistré : ", "XML summary saved: ") + dialog.FileName;
            _status.InfoColor = UiTheme.Success;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, L.T("L'enregistrement a échoué.\n\n", "Saving failed.\n\n") + ex.Message, "KOVARAM",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowHelp()
    {
        MessageBox.Show(this, L.T(
                "Analyse détaillée de la mémoire physique.\n\n" +
                "• F5 actualise ; Ctrl+Tab change d'onglet.\n" +
                "• Physical Pages : survolez une page pour l'identifier.\n" +
                "• File Summary : double-cliquez sur un fichier pour voir ses pages.\n" +
                "• Ctrl+C copie les lignes d'une grille.\n" +
                "• Sans administrateur, les onglets PFN et fichiers sont limités.",
                "Detailed physical memory analysis.\n\n" +
                "• F5 refreshes; Ctrl+Tab switches tabs.\n" +
                "• Physical Pages: hover a page to identify it.\n" +
                "• File Summary: double-click a file to see its pages.\n" +
                "• Ctrl+C copies grid rows.\n" +
                "• Without administrator, PFN and file tabs are limited."),
            L.T("Aide KOVARAM", "KOVARAM help"), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
