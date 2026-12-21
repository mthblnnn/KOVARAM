using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Kovaram.Memory;

namespace Kovaram.Ui;

/// <summary>
/// Carte des pages physiques : chaque pixel agrège N pages et prend la couleur
/// du type d'utilisation dominant. Défilement si la carte dépasse la fenêtre.
/// </summary>
public sealed class PageMapControl : ScrollableControl
{
    private const int BlockSize = 2;
    private Bitmap? _bitmap;
    private PfnSnapshot? _pfn;
    private IReadOnlyList<PhysicalRange> _ranges = Array.Empty<PhysicalRange>();
    private int _cols;
    private int _rows;
    private int _pagesPerPixel = 1;
    private int _requestedPagesPerPixel;

    public event Action<string>? HoverInfo;
    public string Summary { get; private set; } = "";

    public PageMapControl()
    {
        AutoScroll = true;
        BackColor = UiTheme.Surface;
        DoubleBuffered = true;
        ResizeRedraw = true;
        Cursor = Cursors.Cross;
    }

    /// <summary>0 = automatique. La valeur est ajustée pour ne pas dépasser ~4 M de pixels.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int PagesPerPixel
    {
        get => _requestedPagesPerPixel;
        set
        {
            _requestedPagesPerPixel = Math.Max(0, value);
            Rebuild();
        }
    }

    public void SetData(PfnSnapshot pfn, IReadOnlyList<PhysicalRange> ranges)
    {
        _pfn = pfn;
        _ranges = ranges;
        Rebuild();
    }

    public void ClearData()
    {
        _pfn = null;
        _ranges = Array.Empty<PhysicalRange>();
        _bitmap?.Dispose();
        _bitmap = null;
        _cols = _rows = 0;
        Summary = "";
        AutoScrollMinSize = Size.Empty;
        Invalidate();
    }

    private void Rebuild()
    {
        if (_pfn is null || _pfn.Count <= 0)
        {
            ClearData();
            return;
        }

        int count = _pfn.Count;
        int minimum = Math.Max(1, (int)Math.Ceiling(count / 4_000_000.0));
        int pp = _requestedPagesPerPixel <= 0 ? minimum : Math.Max(_requestedPagesPerPixel, minimum);

        int pixelCount = (int)Math.Ceiling(count / (double)pp);
        int cols = Math.Max(32, (int)Math.Ceiling(Math.Sqrt(pixelCount * 1.55)));
        int rows = Math.Max(1, (int)Math.Ceiling(pixelCount / (double)cols));

        if ((long)cols * rows > 4_200_000)
        {
            // Sécurité supplémentaire pour les très grosses mémoires.
            pp = (int)Math.Ceiling(count / 4_000_000.0);
            pixelCount = (int)Math.Ceiling(count / (double)pp);
            cols = Math.Max(32, (int)Math.Ceiling(Math.Sqrt(pixelCount * 1.55)));
            rows = Math.Max(1, (int)Math.Ceiling(pixelCount / (double)cols));
        }

        var bitmap = new Bitmap(cols, rows, PixelFormat.Format32bppPArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, cols, rows), ImageLockMode.WriteOnly,
            PixelFormat.Format32bppPArgb);

        try
        {
            unsafe
            {
                Span<int> useCounts = stackalloc int[16];
                Span<int> listCounts = stackalloc int[8];
                byte* scan0 = (byte*)data.Scan0;
                int background = UiTheme.WindowBack.ToArgb();

                for (int y = 0; y < rows; y++)
                {
                    int* row = (int*)(scan0 + y * data.Stride);
                    for (int x = 0; x < cols; x++)
                    {
                        int pixel = y * cols + x;
                        int start = pixel * pp;
                        if (start >= count)
                        {
                            row[x] = background;
                            continue;
                        }

                        int end = Math.Min(start + pp, count);
                        useCounts.Clear();
                        listCounts.Clear();

                        for (int i = start; i < end; i++)
                        {
                            var entry = _pfn.GetEntry(i);
                            if ((uint)entry.Use < 16) useCounts[entry.Use]++;
                            if ((uint)entry.List < 8) listCounts[entry.List]++;
                        }

                        int dominantUse = 0;
                        int best = useCounts[0];
                        for (int u = 1; u < 16; u++)
                        {
                            if (useCounts[u] > best)
                            {
                                best = useCounts[u];
                                dominantUse = u;
                            }
                        }

                        Color color = PageNames.UseColors[dominantUse];
                        int n = end - start;
                        if (listCounts[(int)PageList.Zero] + listCounts[(int)PageList.Free] > n / 2)
                            color = Color.FromArgb(0x2A, 0x31, 0x44);
                        else if (listCounts[(int)PageList.Bad] > n / 2)
                            color = Color.FromArgb(0x0A, 0x0A, 0x0A);
                        else if (listCounts[(int)PageList.Standby] > n / 2)
                            color = UiTheme.Blend(color, Color.White, 0.28);

                        row[x] = color.ToArgb();
                    }
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        _bitmap?.Dispose();
        _bitmap = bitmap;
        _cols = cols;
        _rows = rows;
        _pagesPerPixel = pp;

        AutoScrollMinSize = new Size(_cols * BlockSize + 1, _rows * BlockSize + 1);
        Summary = L.T($"1 pixel = {_pagesPerPixel:N0} page(s) · carte {_cols:N0} × {_rows:N0} pixels · {count:N0} pages valides affichées",
                      $"1 pixel = {_pagesPerPixel:N0} page(s) · map {_cols:N0} × {_rows:N0} pixels · {count:N0} valid pages shown");
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (_bitmap is null) return;

        e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        e.Graphics.SmoothingMode = SmoothingMode.None;

        int x = AutoScrollPosition.X;
        int y = AutoScrollPosition.Y;
        e.Graphics.DrawImage(_bitmap, new Rectangle(x, y, _cols * BlockSize, _rows * BlockSize));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        HoverInfo?.Invoke(DescribeAt(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        HoverInfo?.Invoke("");
    }

    private string DescribeAt(Point location)
    {
        if (_pfn is null || _bitmap is null || _cols == 0)
            return "";

        int x = (location.X - AutoScrollPosition.X) / BlockSize;
        int y = (location.Y - AutoScrollPosition.Y) / BlockSize;
        if (x < 0 || y < 0 || x >= _cols || y >= _rows)
            return "";

        int index = (y * _cols + x) * _pagesPerPixel;
        if (index >= _pfn.Count)
            return "";

        int lastIndex = Math.Min(index + _pagesPerPixel, _pfn.Count) - 1;
        ulong firstPfn = _pfn.IndexToPfn(index, _ranges);
        ulong lastPfn = _pfn.IndexToPfn(lastIndex, _ranges);
        if (firstPfn == ulong.MaxValue)
            return "";

        var entry = _pfn.GetEntry(index);
        string pages = _pagesPerPixel == 1
            ? L.T($"PFN 0x{firstPfn:X} · adresse 0x{firstPfn << 12:X12}", $"PFN 0x{firstPfn:X} · address 0x{firstPfn << 12:X12}")
            : $"PFN 0x{firstPfn:X}–0x{lastPfn:X} ({_pagesPerPixel:N0} pages)";

        string detail = entry.Use switch
        {
            (int)PageUse.MappedFile => _pfn.ResolveFile(entry.Key),
            (int)PageUse.ProcessPrivate => _pfn.ResolveProcess(entry.Key, out _),
            _ => "",
        };

        return $"{pages}   ·   {PageNames.ListName(entry.List)}   ·   {PageNames.UseName(entry.Use)}   ·   " +
               L.T("priorité ", "priority ") + PageNames.PriorityName(entry.Priority) +
               (string.IsNullOrWhiteSpace(detail) ? "" : $"   ·   {detail}") +
               (_pagesPerPixel > 1 ? L.T("   ·   (détail de la 1re page)", "   ·   (first page details)") : "");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _bitmap?.Dispose();
        base.Dispose(disposing);
    }
}
