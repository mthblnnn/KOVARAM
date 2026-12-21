using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Kovaram.Interop;

namespace Kovaram.Ui;

public sealed partial class MainForm
{
    private const float CanvasWidth = 1380;
    private const float CanvasHeight = 860;
    private const float Center = 1055;
    private const int DashboardMarkTop = 168;
    private static readonly Rectangle MarkArea = new(991, 153, 128, 128);
    private static readonly Color CanvasColor = Color.FromArgb(5, 5, 10);
    private static readonly Color Ink = Color.White;
    private static readonly Color Muted = Color.FromArgb(179, 177, 195);
    private static readonly Color Active = Color.FromArgb(137, 226, 180);
    private readonly GraphicsPath _letter = MakeLetter();
    private float ScaleFactor => Math.Max(.05f, Math.Min(ClientSize.Width / CanvasWidth, ClientSize.Height / CanvasHeight));
    private float CanvasLeft => (ClientSize.Width - CanvasWidth * ScaleFactor) / 2;
    private float CanvasTop => (ClientSize.Height - CanvasHeight * ScaleFactor) / 2;
    private int CornerRadius => Math.Max(12, (int)Math.Round(23 * ScaleFactor));

    private static GraphicsPath MakeLetter()
    {
        var path = new GraphicsPath();
        path.AddPolygon(new PointF[] {new(0,0), new(123,0), new(123,216), new(366,0), new(576,0), new(0,463)});
        path.AddPolygon(new PointF[] {new(248,295), new(353,213), new(577,437), new(394,437)});
        return path;
    }

    private void PlaceControls()
    {
        float scale = ScaleFactor;
        int dot = Math.Max(12, (int)Math.Round(26 * scale));
        int edge = Math.Max(12, (int)Math.Round(15 * scale));
        int top = Math.Max(11, (int)Math.Round(12 * scale));
        _close.Bounds = new Rectangle(ClientSize.Width - edge - dot, top, dot, dot);
        _maximize.Bounds = new Rectangle(_close.Left - dot, top, dot, dot);
        _minimize.Bounds = new Rectangle(_maximize.Left - dot, top, dot, dot);
        PlaceAction(_notes, 91, 190, 476, 142);
        PlaceAction(_previousNote, 332, 357, 39, 38);
        PlaceAction(_nextNote, 378, 357, 39, 38);
        if (_cleanup is null) PlaceAction(_notesButton, 432, 357, 139, 38);
        else PlaceAction(_notesButton, 432, 145, 139, 32);
        PlaceAction(_primary, 845, 539, 420, 51);
        PlaceAction(_secondary, 845, 601, 204, 45);
        PlaceAction(_tools, 1061, 601, 204, 45);
        PlaceAction(_cpu, 845, 704, 204, 35);
        PlaceAction(_gpu, 1061, 704, 204, 35);
        PlaceAction(_updateButton, 1085, 797, 180, 34);
    }

    private void PlaceAction(Control button, int x, int y, int width, int height)
    {
        button.Bounds = Rectangle.Round(ToClient(new Rectangle(x, y, width, height)));
    }

    private RectangleF ToClient(Rectangle logical) => new(CanvasLeft + logical.X * ScaleFactor,
        CanvasTop + logical.Y * ScaleFactor, logical.Width * ScaleFactor, logical.Height * ScaleFactor);

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var background = new SolidBrush(CanvasColor))
            g.FillRectangle(background, e.ClipRectangle);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        if (_ready && Rectangle.Ceiling(ToClient(MarkArea)).Contains(e.ClipRectangle))
        {
            g.TranslateTransform(CanvasLeft, CanvasTop);
            g.ScaleTransform(ScaleFactor, ScaleFactor);
            PaintBackdrop(g);
            PaintDashboardMark(g);
            return;
        }
        using (var edge = new Pen(Color.FromArgb(46, 255, 255, 255)))
        {
            using var outline = UiTheme.RoundedRect(new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1),
                WindowState == FormWindowState.Maximized ? 0 : CornerRadius);
            g.DrawPath(edge, outline);
        }
        g.TranslateTransform(CanvasLeft, CanvasTop);
        g.ScaleTransform(ScaleFactor, ScaleFactor);

        double t = _loadingTime.Elapsed.TotalSeconds;
        PaintBackdrop(g);
        using (var divider = new Pen(Color.FromArgb(24, Ink)))
            g.DrawLine(divider, 68, 782, 1265, 782);
        PaintContact(g, 68, Glyph.Discord, "Discord", Color.FromArgb(166, 167, 255));
        PaintContact(g, 232, Glyph.Instagram, "Instagram", Color.FromArgb(237, 167, 209));
        PaintIdentity(g);
        if (_ready)
        {
            if (_cleanup is null) PaintReleaseNotes(g);
            else PaintCleanup(g, _cleanup);
            PaintDashboard(g);
        }
        else PaintLoading(g, t);
    }

    private static void PaintBackdrop(Graphics g)
    {
        PaintGlow(g, new PointF(400, 284), 580, Color.FromArgb(150, 58, 42, 134));
        PaintGlow(g, new PointF(718, 842), 442, Color.FromArgb(110, 90, 16, 36));
        PaintGlow(g, new PointF(1408, 817), 304, Color.FromArgb(70, 14, 58, 64));
    }

    private void PaintButtonBackdrop(Graphics g, Rectangle controller)
    {
        var state = g.Save();
        g.TranslateTransform(CanvasLeft - controller.X, CanvasTop - controller.Y);
        g.ScaleTransform(ScaleFactor, ScaleFactor);
        PaintBackdrop(g);
        if (Rectangle.Ceiling(ToClient(NotesPanel)).Contains(controller))
            PaintNotesSurface(g);
        g.Restore(state);
    }

    private void PaintIdentity(Graphics g)
    {
        Write(g, "KOVA RAM", 19, FontStyle.Bold, Ink, 25, 16);

        var state = g.Save();
        g.TranslateTransform(93, 439);
        g.ScaleTransform(.70f, .70f);
        using (var edge = new Pen(Color.FromArgb(104, 139, 120, 255), 2.2f))
        {
            double reveal = _ready ? 1 : Math.Clamp((_loadingTime.Elapsed.TotalSeconds - .12) / 1.65, 0, 1);
            if (reveal < 1)
                edge.DashPattern = [Math.Max(.01f, (float)reveal * 970), 1500];
            g.DrawPath(edge, _letter);
        }
        g.Restore(state);

        string first = "Your memory,", second = "under control.";
        int chars = _ready ? 40 : Math.Max(0, (int)((_loadingTime.Elapsed.TotalSeconds - .25) * 22));
        Write(g, first[..Math.Min(chars, first.Length)], 54, FontStyle.Bold, Ink, 62, 625);
        Write(g, second[..Math.Clamp(chars - first.Length, 0, second.Length)], 54, FontStyle.Bold,
            Color.FromArgb(157, 151, 174), 62, 681);
    }

    private void PaintLoading(Graphics g, double t)
    {
        float target = _startupStage switch { 0 => .18f, 1 => .5f, 2 => .96f, _ => 1f };
        float progress = _startupStage == 3
            ? .96f + .04f * Math.Clamp((float)System.Diagnostics.Stopwatch.GetElapsedTime(_startupComplete).TotalSeconds / .2f, 0, 1)
            : Math.Min(target, (float)(t / 2.58));
        float position = (float)(t * 210 % 360);
        PaintMedallion(g, position, 88);
        Write(g, "Starting KOVA RAM", 26, FontStyle.Bold, Ink, Center, 278, centered: true);
        string step = _startupStage switch
        {
            0 => "Reading Windows counters",
            1 => "Checking the tray plugin",
            2 => "Preparing the dashboard",
            _ => "Ready",
        };
        int typed = Math.Min(step.Length, Math.Max(0, (int)(t * 24)));
        Write(g, step[..typed], 14, FontStyle.Regular, Muted, 845, 353);
        Write(g, $"{progress * 100:0}%", 13, FontStyle.Bold, Lavender, 1218, 353);
        PaintBar(g, 381, progress);
    }

    private void PaintDashboard(Graphics g)
    {
        float load = Math.Clamp(_pressure.LoadPercent / 100f, 0, 1);
        PaintDashboardMark(g);
        Write(g, L.T("Mémoire vive", "Physical memory"), 22, FontStyle.Bold, Ink, Center, 278, centered: true);
        string usage = _pressure.TotalMb == 0 ? "—"
            : $"{SizeInGb(Math.Max(0, _pressure.TotalMb - _pressure.AvailMb))} / {SizeInGb(_pressure.TotalMb)}";
        Write(g, usage, 48, FontStyle.Bold, Ink, Center, 312, centered: true);
        PaintBar(g, 381, load);
        string details = _pressure.TotalMb == 0 ? L.T("Mesure indisponible", "Memory stats unavailable")
            : $"{SizeInGb(_pressure.AvailMb)} {L.T("disponibles", "available")}  ·  {SizeInGb(_pressure.StandbyMb)} {L.T("de cache standby", "standby cache")}";
        Write(g, details, 15, FontStyle.Regular, Muted, Center, 398, centered: true);
        PaintStatus(g);
        PaintUsage(g, 845, "CPU", _usage.Cpu, Color.FromArgb(153, 145, 255));
        PaintUsage(g, 1061, "GPU", _usage.Gpu, Color.FromArgb(214, 143, 226));
        string activity = _cleanup is null ? _feedback ?? "" : "";
        if (!string.IsNullOrEmpty(activity))
        {
            using var font = new Font("Segoe UI", 13, FontStyle.Regular, GraphicsUnit.Pixel);
            using var ink = new SolidBrush(Muted);
            using var format = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
            g.DrawString(activity, font, ink, new RectangleF(817, 748, 476, 29), format);
        }
    }

    private static string UsageLabel(int? value) => value.HasValue ? $"{value}%" : "—";

    private static void PaintUsage(Graphics g, int x, string label, int? value, Color accent)
    {
        Write(g, label, 13, FontStyle.Bold, Muted, x + 2, 661);
        using var font = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel);
        using var text = new SolidBrush(value.HasValue ? Ink : Muted);
        using var alignment = new StringFormat { Alignment = StringAlignment.Far };
        g.DrawString(UsageLabel(value), font, text, x + 202, 661, alignment);
        using var track = new Pen(Color.FromArgb(45, accent), 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(track, x + 3, 688, x + 201, 688);
        if (value is > 0)
        {
            using var fill = new Pen(accent, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(fill, x + 3, 688, x + 3 + 198 * value.Value / 100f, 688);
        }
    }

    private static string SizeInGb(long mb)
    {
        string amount = (mb / 1024d).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        return L.En ? $"{amount} GB" : $"{amount.Replace('.', ',')} Go";
    }

    private void PaintStatus(Graphics g)
    {
        using var panel = UiTheme.RoundedRect(new Rectangle(845, 433, 420, 83), 16);
        using var fill = new SolidBrush(Color.FromArgb(16, 14, 25));
        using var edge = new Pen(Color.FromArgb(79, 132, 112, 184));
        g.FillPath(fill, panel);
        g.DrawPath(edge, panel);
        using (var divider = new Pen(Color.FromArgb(47, 150, 131, 207)))
            g.DrawLine(divider, 1055, 446, 1055, 502);

        Color pluginColor = _plugin.Active && !_plugin.Legacy ? Active : Lavender;
        using (var light = new SolidBrush(pluginColor))
            g.FillEllipse(light, 862, 475, 7, 7);
        Write(g, "PLUGIN", 11, FontStyle.Bold, Muted, 861, 448);
        string plugin = _plugin.Legacy ? "Update available" : _plugin.Active ? "Active" : _plugin.Installed ? "Stopped" : "Not installed";
        Write(g, plugin, 16, FontStyle.Bold, pluginColor, 876, 467);
        if (_plugin.Installed && !_plugin.Legacy)
            Write(g, "Starts at Windows sign-in", 11, FontStyle.Regular, Muted, 861, 493);

        Write(g, "MEMORY PRESSURE", 11, FontStyle.Bold, Muted, 1073, 448);
        Color pressure = _pressure.IsHigh ? Color.FromArgb(255, 188, 144) : Ink;
        string level = _pressure.LevelName;
        Write(g, char.ToUpperInvariant(level[0]) + level[1..], 16, FontStyle.Bold, pressure, 1073, 467);
        Write(g, $"{_pressure.LoadPercent}% of physical memory in use", 11, FontStyle.Regular, Muted, 1073, 493);
    }

    private void PaintDashboardMark(Graphics g) =>
        PaintMedallion(g, -90, Math.Clamp(_pressure.LoadPercent * 3.6f, 0, 360));

    private void PaintMedallion(Graphics g, float start, float sweep)
    {
        var face = new RectangleF(Center - 46, DashboardMarkTop, 92, 92);
        var ring = RectangleF.Inflate(face, 7, 7);
        float cy = DashboardMarkTop + 46;
        using (var rim = new Pen(Color.FromArgb(82, 117, 118, 166), 2.5f))
            g.DrawEllipse(rim, ring);
        if (sweep > 0)
        {
            using var color = new LinearGradientBrush(ring, Color.FromArgb(109, 141, 255), Color.FromArgb(221, 175, 253), 53f);
            using var progress = new Pen(color, 3.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(progress, ring, start, sweep);
        }

        using (var disk = new LinearGradientBrush(face, Color.FromArgb(40, 42, 75), Color.FromArgb(14, 14, 28), 58f))
            g.FillEllipse(disk, face);
        using (var bevel = new Pen(Color.FromArgb(94, 146, 142, 212)))
            g.DrawEllipse(bevel, face);
        double phase = _loadingTime.Elapsed.TotalSeconds * 1.8;
        float scale = .087f + .0025f * (float)Math.Sin(phase);
        using var logo = new LinearGradientBrush(_letter.GetBounds(), Color.FromArgb(243, 234, 255),
            Color.FromArgb(141, 155, 251), 53f + 36f * (float)Math.Sin(phase));
        var state = g.Save();
        g.TranslateTransform(Center - 288.5f * scale, cy - 231.5f * scale + (float)Math.Sin(phase) * 1.8f);
        g.ScaleTransform(scale, scale);
        g.FillPath(logo, _letter);
        g.Restore(state);
    }

    private static void PaintBar(Graphics g, int y, float progress)
    {
        var bar = new RectangleF(845, y, 420, 3);
        using var track = new SolidBrush(Color.FromArgb(44, 255, 255, 255));
        g.FillRectangle(track, bar);
        bar.Width *= progress;
        if (bar.Width <= 1) return;
        using var fill = CreateGradient(bar);
        g.FillRectangle(fill, bar);
    }

    private static LinearGradientBrush CreateGradient(RectangleF bounds) => new(bounds, Color.RoyalBlue, Color.HotPink, 0f)
    {
        InterpolationColors = new ColorBlend
        {
            Colors = [Color.FromArgb(61, 123, 255), Color.FromArgb(130, 101, 255), Color.FromArgb(255, 106, 154)],
            Positions = [0f, .6f, 1f],
        },
    };

    private static void PaintGlow(Graphics g, PointF center, float radius, Color color)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(center.X - radius, center.Y - radius, radius * 2, radius * 2);
        using var brush = new PathGradientBrush(path)
        {
            CenterColor = color,
            SurroundColors = [Color.FromArgb(0, color)],
            CenterPoint = center,
        };
        g.FillPath(brush, path);
    }

    private static void Write(Graphics g, string value, float size, FontStyle style, Color color, float x, float y,
        bool centered = false)
    {
        using var font = new Font("Segoe UI", size, style, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var format = new StringFormat { Alignment = centered ? StringAlignment.Center : StringAlignment.Near };
        g.DrawString(value, font, brush, x, y, format);
    }

    private sealed class KovaButton : Button
    {
        private readonly bool _primary;
        private readonly string? _symbol;
        private bool _hover;
        private bool _selected;
        private Glyph _glyph;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Glyph IconGlyph
        {
            get => _glyph;
            set
            {
                if (_glyph == value) return;
                _glyph = value;
                Invalidate();
            }
        }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
            }
        }

        public KovaButton(bool primary, Glyph glyph = Glyph.None) : this()
        {
            _primary = primary;
            _glyph = glyph;
        }
        public KovaButton(string symbol) : this()
        {
            _symbol = symbol;
        }

        private KovaButton()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = CanvasColor;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var background = new SolidBrush(CanvasColor))
                g.FillRectangle(background, ClientRectangle);
            if (Parent is MainForm main) main.PaintButtonBackdrop(g, Bounds);
            if (_symbol is not null)
            {
                bool chromeHovered = Parent is MainForm mainWindow &&
                    new Rectangle(mainWindow._minimize.Left, Top, mainWindow._close.Right - mainWindow._minimize.Left, Height)
                        .Contains(mainWindow.PointToClient(Cursor.Position));
                float size = Math.Max(10, Width * (Capture ? .46f : .52f));
                float cx = Width / 2f, cy = Height / 2f;
                Color color = _symbol switch
                {
                    "−" => Color.FromArgb(255, 189, 46),
                    "□" => Color.FromArgb(40, 201, 65),
                    _ => Color.FromArgb(255, 95, 87),
                };
                using var dot = new SolidBrush(color);
                g.FillEllipse(dot, cx - size / 2, cy - size / 2, size, size);
                if (!chromeHovered && !_hover && !Focused) return;
                float r = size * .22f;
                using var glyph = new Pen(Color.FromArgb(_hover || Focused ? 225 : 150, 40, 30, 25), Math.Max(1f, size * .09f))
                    { StartCap = LineCap.Round, EndCap = LineCap.Round };
                if (_symbol == "−") g.DrawLine(glyph, cx-r, cy, cx+r, cy);
                else if (_symbol == "×")
                {
                    g.DrawLine(glyph, cx-r, cy-r, cx+r, cy+r);
                    g.DrawLine(glyph, cx+r, cy-r, cx-r, cy+r);
                }
                else
                {
                    using var arrows = new SolidBrush(glyph.Color);
                    g.FillPolygon(arrows, new PointF[] { new(cx-r, cy-r), new(cx+r*.45f, cy-r), new(cx-r, cy+r*.45f) });
                    g.FillPolygon(arrows, new PointF[] { new(cx+r, cy+r), new(cx-r*.45f, cy+r), new(cx+r, cy-r*.45f) });
                }
                return;
            }

            var bounds = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            using var pill = UiTheme.RoundedRect(bounds, bounds.Height / 2);
            using Brush fill = _primary && Enabled
                ? new LinearGradientBrush(bounds, Color.FromArgb(55, 75, 193), Color.FromArgb(106, 58, 211), 0f)
                : new SolidBrush(Selected ? Color.FromArgb(37, 28, 62) : Color.FromArgb(17, 15, 25));
            using var edge = new Pen(Color.FromArgb(Focused && ShowFocusCues ? 215 : _hover ? 144 : Selected ? 112 : 63,
                Color.FromArgb(198, 185, 241)));
            g.FillPath(fill, pill);
            if (Enabled && (_hover || Capture))
            {
                using var overlay = new SolidBrush(Capture ? Color.FromArgb(45, Color.Black) : Color.FromArgb(20, Ink));
                g.FillPath(overlay, pill);
            }
            g.DrawPath(edge, pill);
            using var font = new Font("Segoe UI", Math.Max(10, Height * .31f), FontStyle.Bold, GraphicsUnit.Pixel);
            using var text = new SolidBrush(Enabled ? Ink : Muted);
            using var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap,
            };
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            if (_glyph == Glyph.None)
            {
                g.DrawString(Text, font, text, bounds, format);
                return;
            }

            float iconSize = Math.Clamp(Height * .42f, 11, 21);
            float gap = Math.Min(10, Height * .22f);
            float labelWidth = Text.Length == 0 ? 0 : (float)Math.Ceiling(g.MeasureString(Text, font).Width + font.Size);
            float groupWidth = labelWidth == 0 ? iconSize : Math.Min(bounds.Width - 14, iconSize + gap + labelWidth);
            float left = bounds.Left + (bounds.Width - groupWidth) / 2;
            DrawGlyph(g, _glyph, new RectangleF(left, bounds.Top + (bounds.Height - iconSize) / 2, iconSize, iconSize),
                Enabled ? _primary ? Ink : Lavender : Muted);
            if (labelWidth > 0)
                g.DrawString(Text, font, text, new RectangleF(left + iconSize + gap, bounds.Top,
                    Math.Max(1, groupWidth - iconSize - gap), bounds.Height), format);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
    }
}
