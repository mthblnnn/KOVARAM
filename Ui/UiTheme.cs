using System.Drawing.Drawing2D;
using System.Reflection;

namespace Kovaram.Ui;

/// <summary>Palette, polices et dessin communs à l'interface.</summary>
internal static class UiTheme
{
    public static readonly Font BaseFont = CreateFont(9.5F, FontStyle.Regular);
    public static readonly Font StrongFont = CreateFont(9.5F, FontStyle.Bold);
    public static readonly Font SmallFont = CreateFont(8.5F, FontStyle.Regular);
    public static readonly Font TitleFont = CreateFont(15F, FontStyle.Bold);
    public static readonly Font MonoFont = new("Consolas", 9F);
    public static readonly Font SectionFont = CreateFont(11.5F, FontStyle.Bold);
    public static readonly Font StatFont = CreateFont(11F, FontStyle.Bold);
    public static readonly Font GaugeFont = CreateFont(26F, FontStyle.Bold);
    public static readonly Font TinyFont = CreateFont(7.5F, FontStyle.Regular);
    public static readonly Font TinyIcon = CreateIcon(9F);

    private static Font CreateIcon(float size)
    {
        foreach (var family in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
        {
            var f = new Font(family, size);
            if (f.Name.Equals(family, StringComparison.OrdinalIgnoreCase))
                return f;
            f.Dispose();
        }
        return SmallFont;
    }

    private static Font CreateFont(float size, FontStyle style)
    {
        // Segoe UI Variable Text est la police de Windows 11 ; Segoe UI reste le repli.
        foreach (var family in new[] { "Segoe UI Variable Text", "Segoe UI" })
        {
            var font = new Font(family, size, style);
            if (font.Name.Equals(family, StringComparison.OrdinalIgnoreCase))
                return font;
            font.Dispose();
        }
        return new Font(FontFamily.GenericSansSerif, size, style);
    }

    // Palette Kova : noirs profonds, un seul bleu électrique, halo violet.
    public static readonly Color WindowBack = Color.FromArgb(0x05, 0x07, 0x0B);
    public static readonly Color Surface = Color.FromArgb(0x09, 0x0C, 0x12);
    public static readonly Color SurfaceMuted = Color.FromArgb(0x0D, 0x11, 0x19);
    public static readonly Color SurfaceRaised = Color.FromArgb(0x14, 0x19, 0x24);
    public static readonly Color Border = Color.FromArgb(0x18, 0x1E, 0x2B);
    public static readonly Color BorderStrong = Color.FromArgb(0x23, 0x2B, 0x3D);
    public static readonly Color TextStrong = Color.FromArgb(0xF2, 0xF5, 0xFA);
    public static readonly Color Text = Color.FromArgb(0xC3, 0xCA, 0xD6);
    public static readonly Color Muted = Color.FromArgb(0x7A, 0x84, 0x97);
    public static readonly Color Disabled = Color.FromArgb(0x55, 0x5D, 0x72);

    public static readonly Color Accent = Color.FromArgb(0x3D, 0x7B, 0xFF);
    public static readonly Color AccentHover = Color.FromArgb(0x5B, 0x9C, 0xFF);
    public static readonly Color AccentPressed = Color.FromArgb(0x2A, 0x63, 0xE6);
    public static readonly Color AccentSoft = Color.FromArgb(0x0F, 0x1D, 0x3D);
    public static readonly Color Accent2 = Color.FromArgb(0x8B, 0x6C, 0xFF);
    public static readonly Color Accent2Soft = Color.FromArgb(0x1A, 0x14, 0x40);
    public static readonly Color Selection = Color.FromArgb(0x10, 0x20, 0x45);

    public static readonly Color Success = Color.FromArgb(0x1F, 0xCB, 0x84);
    public static readonly Color SuccessSoft = Color.FromArgb(0x0F, 0x2E, 0x26);
    public static readonly Color Warning = Color.FromArgb(0xF5, 0xA5, 0x24);
    public static readonly Color WarningSoft = Color.FromArgb(0x2F, 0x25, 0x0E);
    public static readonly Color Danger = Color.FromArgb(0xF0, 0x54, 0x54);
    public static readonly Color DangerSoft = Color.FromArgb(0x35, 0x16, 0x1A);
    public static readonly Color Info = Color.FromArgb(0x5B, 0x9C, 0xFF);
    public static readonly Color InfoSoft = Color.FromArgb(0x13, 0x23, 0x3D);
    public static readonly Color TotalRow = Color.FromArgb(0x0D, 0x11, 0x19);
    public static readonly Color TotalRowHeader = Color.FromArgb(0x14, 0x19, 0x24);

    // Anciens noms conservés pour les vues existantes.
    public static readonly Color HeaderBack = SurfaceMuted;
    public static readonly Color GridBack = Surface;
    public static readonly Color GridAlternate = Color.FromArgb(0x0B, 0x0F, 0x16);
    public static readonly Color BannerLimited = WarningSoft;
    public static readonly Color BannerDemo = InfoSoft;
    public static readonly Color BannerError = DangerSoft;

    /// <summary>Couleur selon la charge : vert → jaune → rouge.</summary>
    public static Color LoadColor(double percent) => percent switch
    {
        < 60 => Success,
        < 75 => Blend(Success, Warning, (percent - 60) / 15),
        < 90 => Blend(Warning, Danger, (percent - 75) / 15),
        _ => Danger,
    };

    // ----- Barre de titre et barres de défilement sombres (Windows 10 1809+ / 11) -----
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? appName, string? idList);

    public static void ApplyDarkTitleBar(Form form)
    {
        try
        {
            int on = 1;
            if (DwmSetWindowAttribute(form.Handle, 20, ref on, 4) != 0)
                DwmSetWindowAttribute(form.Handle, 19, ref on, 4);
            int caption = WindowBack.R | (WindowBack.G << 8) | (WindowBack.B << 16);
            DwmSetWindowAttribute(form.Handle, 35, ref caption, 4); // DWMWA_CAPTION_COLOR (Win11)
            int text = TextStrong.R | (TextStrong.G << 8) | (TextStrong.B << 16);
            DwmSetWindowAttribute(form.Handle, 36, ref text, 4);
            int corner = 2; // coins arrondis
            DwmSetWindowAttribute(form.Handle, 33, ref corner, 4);
        }
        catch
        {
            // ancienne version de Windows : barre de titre système
        }
    }

    /// <summary>Applique le thème sombre de l'explorateur (barres de défilement) au contrôle et à ses enfants.</summary>
    public static void ApplyDarkScrollbars(Control control)
    {
        void Apply(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }

        if (control.IsHandleCreated) Apply(control);
        else control.HandleCreated += (_, _) => Apply(control);
        foreach (Control child in control.Controls)
        {
            if (child is ScrollBar or DataGridView or ListBox or TextBoxBase)
                ApplyDarkScrollbars(child);
        }
    }

    public static DataGridView CreateGrid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Surface,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 38,
            EditMode = DataGridViewEditMode.EditProgrammatically,
            EnableHeadersVisualStyles = false,
            GridColor = Border,
            MultiSelect = true,
            ReadOnly = true,
            RowHeadersVisible = false,
            RowTemplate = { Height = 24 },
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            StandardTab = true,
            Font = BaseFont,
        };

        grid.DefaultCellStyle.BackColor = Surface;
        grid.DefaultCellStyle.ForeColor = Text;
        grid.DefaultCellStyle.SelectionBackColor = Selection;
        grid.DefaultCellStyle.SelectionForeColor = TextStrong;
        grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        grid.AlternatingRowsDefaultCellStyle.BackColor = GridAlternate;
        grid.ColumnHeadersDefaultCellStyle.BackColor = SurfaceMuted;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
        grid.ColumnHeadersDefaultCellStyle.Font = StrongFont;
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = SurfaceMuted;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = TextStrong;
        grid.RowHeadersDefaultCellStyle.BackColor = SurfaceMuted;

        grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        SetDoubleBuffered(grid);
        ApplyDarkScrollbars(grid);
        return grid;
    }

    public static DataGridViewTextBoxColumn TextColumn(string header, string property, int fillWeight = 100,
        DataGridViewContentAlignment alignment = DataGridViewContentAlignment.MiddleLeft,
        string? format = null)
    {
        var column = new DataGridViewTextBoxColumn
        {
            HeaderText = header,
            DataPropertyName = property,
            FillWeight = fillWeight,
            Width = fillWeight,
            SortMode = DataGridViewColumnSortMode.Automatic,
            DefaultCellStyle = { Alignment = alignment },
        };
        if (format is not null)
            column.DefaultCellStyle.Format = format;
        return column;
    }

    public static DataGridViewTextBoxColumn HexColumn(string header, int fillWeight = 100)
    {
        var column = TextColumn(header, "", fillWeight, DataGridViewContentAlignment.MiddleRight);
        column.DefaultCellStyle.Font = MonoFont;
        return column;
    }

    public static void SetDoubleBuffered(Control control)
    {
        try
        {
            typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(control, true);
        }
        catch
        {
            // le double tampon est une optimisation, pas une exigence
        }
    }

    public static Color Blend(Color a, Color b, double amountOfB)
    {
        double t = Math.Clamp(amountOfB, 0, 1);
        return Color.FromArgb(
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    public static Color ContrastText(Color background)
    {
        int luminance = (299 * background.R + 587 * background.G + 114 * background.B) / 1000;
        return luminance < 120 ? Color.White : Color.Black;
    }

    public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        if (radius <= 0 || bounds.Width <= 1 || bounds.Height <= 1)
        {
            path.AddRectangle(bounds);
            return path;
        }

        int d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        var arc = new Rectangle(bounds.X, bounds.Y, d, d);
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - d;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - d;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.X;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void PaintRounded(Graphics g, Rectangle bounds, Color fill, Color? border = null,
        int radius = 6, int borderWidth = 1)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        using var path = RoundedRect(rect, radius);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
        if (border is not null)
        {
            using var pen = new Pen(border.Value, borderWidth);
            g.DrawPath(pen, path);
        }
    }
}
