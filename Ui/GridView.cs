using System.Text;
using Kovaram.Ui.Widgets;

namespace Kovaram.Ui;

/// <summary>
/// Conteneur grille + message d'indisponibilité + note facultative.
/// Utilisé par tous les onglets pour rester cohérent.
/// </summary>
public sealed class GridView : UserControl
{
    private readonly Label _message;
    private readonly Label _note;
    private readonly CardPanel _card;

    public DataGridView Grid { get; }

    public GridView(bool virtualMode = false)
    {
        Dock = DockStyle.Fill;
        BackColor = UiTheme.WindowBack;
        Padding = new Padding(14, 10, 14, 12);

        Grid = UiTheme.CreateGrid();
        if (virtualMode)
        {
            Grid.VirtualMode = true;
            Grid.AllowUserToOrderColumns = false;
        }

        Grid.KeyDown += OnGridKeyDown;
        Grid.ContextMenuStrip = BuildContextMenu();

        _note = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 26,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(2, 0, 8, 0),
            BackColor = UiTheme.WindowBack,
            ForeColor = UiTheme.Muted,
            Font = UiTheme.SmallFont,
            Visible = false,
        };

        _message = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Padding = new Padding(40),
            ForeColor = UiTheme.Muted,
            BackColor = UiTheme.Surface,
            Visible = false,
            Font = new Font(UiTheme.BaseFont.FontFamily, 10F),
        };

        _card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        _card.Controls.Add(Grid);
        _card.Controls.Add(_message);

        Controls.Add(_card);
        Controls.Add(_note);
    }

    public void SetNote(string? text)
    {
        _note.Text = text ?? "";
        _note.Visible = !string.IsNullOrWhiteSpace(text);
    }

    public void ShowMessage(string text)
    {
        _message.Text = text;
        _message.Visible = true;
        _message.BringToFront();
        Grid.Visible = false;
    }

    public void ShowGrid()
    {
        _message.Visible = false;
        Grid.Visible = true;
        Grid.BringToFront();
    }

    private ContextMenuStrip BuildContextMenu()
    {
        var menu = new ContextMenuStrip
        {
            Font = UiTheme.BaseFont,
            ShowImageMargin = false,
        };
        menu.Items.Add(L.T("&Copier", "&Copy"), new Bitmap(1, 1),
            (_, _) => CopyRows(all: false));
        menu.Items.Add(L.T("Copier &tout", "Copy &all"), new Bitmap(1, 1),
            (_, _) => CopyRows(all: true));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(L.T("&Sélectionner tout", "&Select all"), new Bitmap(1, 1),
            (_, _) => Grid.SelectAll());
        menu.Opening += (_, _) =>
        {
            menu.Items[0].Enabled = Grid.SelectedRows.Count > 0;
            menu.Items[1].Enabled = Grid.Rows.Count > 0;
            menu.Items[3].Enabled = Grid.Rows.Count > 0;
        };
        return menu;
    }

    private void OnGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.C)
        {
            CopyRows(all: false);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else if (e.Control && e.KeyCode == Keys.A)
        {
            Grid.SelectAll();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    private void CopyRows(bool all)
    {
        try
        {
            var rows = all
                ? Grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow)
                : Grid.SelectedRows.Cast<DataGridViewRow>();
            var rowList = rows.ToList();
            if (rowList.Count == 0)
                return;

            var sb = new StringBuilder();
            var headers = Grid.Columns.Cast<DataGridViewColumn>()
                .Select(c => c.HeaderText.Replace('\t', ' '));
            sb.AppendLine(string.Join('\t', headers));

            foreach (var row in rowList.OrderBy(r => r.Index))
            {
                var cells = row.Cells.Cast<DataGridViewCell>()
                    .Select(c => Convert.ToString(c.FormattedValue)?.Replace('\t', ' ') ?? "");
                sb.AppendLine(string.Join('\t', cells));
            }

            Clipboard.SetText(sb.ToString());
        }
        catch
        {
            // presse-papiers occupé : on ignore silencieusement
        }
    }
}
