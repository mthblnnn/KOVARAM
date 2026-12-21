using System.Drawing.Drawing2D;
using Kovaram.Interop;
using Kovaram.Memory;

namespace Kovaram.Ui;

public sealed partial class MainForm
{
    private sealed class CleanupView(EmptyKind? kind)
    {
        public readonly IReadOnlyList<EmptyKind> Steps = MemoryActions.Steps(kind);
        public readonly CleanupState?[] States = new CleanupState?[MemoryActions.Steps(kind).Count];
        public CleanupSample? Baseline;
        public CleanupSample? Current;
        public bool Running = true;
        public string Result = "";
    }

    private CleanupView? _cleanup;

    private async Task RunCleanup(EmptyKind? kind)
    {
        if (_busy) return;
        var view = _cleanup = new CleanupView(kind);
        _showHistory = false;
        ShowReleaseControls();
        IProgress<CleanupProgress> progress = new Progress<CleanupProgress>(update =>
        {
            if (IsDisposed || !ReferenceEquals(_cleanup, view) || update.Step >= view.States.Length) return;
            view.Baseline ??= update.Memory;
            view.Current = update.Memory;
            view.States[update.Step] = update.State;
            Invalidate(Rectangle.Ceiling(ToClient(NotesPanel)));
        });

        try { await RunAction(() => MemoryActions.RunInteractive(kind, progress.Report), memoryOperation: true); }
        finally
        {
            view.Result = _feedback ?? "";
            view.Running = false;
            if (!IsDisposed) { ShowReleaseControls(); Invalidate(); }
        }
    }

    private void PaintCleanup(Graphics g, CleanupView view)
    {
        PaintNotesSurface(g);
        DrawGlyph(g, Glyph.Cache, new RectangleF(92, 152, 20, 20), Lavender);
        Write(g, "Memory cleanup", 20, FontStyle.Bold, Ink, 123, 147);
        int completed = view.States.Count(state => state is CleanupState.Completed or CleanupState.Failed);
        int failed = view.States.Count(state => state == CleanupState.Failed);
        string status = view.Running
            ? view.Baseline is null ? "Waiting for Windows approval" : $"{completed} of {view.Steps.Count} steps processed"
            : completed == 0 ? view.Result : $"{completed - failed} of {view.Steps.Count} completed" + (failed > 0 ? $" · {failed} failed" : "");
        Write(g, status, 13, FontStyle.Bold, Lavender, 91, 187);

        const int width = 478;
        using (var track = new Pen(Color.FromArgb(49, 172, 157, 213), 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(track, 92, 215, 92 + width, 215);
        using (var accent = new LinearGradientBrush(new Rectangle(92, 212, width, 6), Color.FromArgb(105, 138, 252), Color.FromArgb(208, 164, 248), 0f))
        using (var line = new Pen(accent, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            float filled = (float)completed / view.Steps.Count * width;
            if (filled > 0) g.DrawLine(line, 92, 215, 92 + filled, 215);
            if (view.Running && filled < width)
            {
                float phase = (float)(_loadingTime.Elapsed.TotalSeconds % 1.1 / 1.1);
                float span = Math.Min(65, width - filled);
                float x = 92 + filled + (width - filled - span) * phase;
                g.DrawLine(line, x, 215, x + span, 215);
            }
        }

        var before = view.Baseline;
        var now = view.Current;
        PaintCleanupDelta(g, 91, "RAM in use", before?.UsedBytes, now?.UsedBytes);
        PaintCleanupDelta(g, 261, "Standby cache", before?.StandbyBytes, now?.StandbyBytes);
        PaintCleanupDelta(g, 430, "Available RAM", before?.AvailableBytes, now?.AvailableBytes, gainIsPositive: true);
        using (var rule = new Pen(Color.FromArgb(39, Lavender))) g.DrawLine(rule, 91, 267, 571, 267);

        for (int i = 0; i < view.Steps.Count; i++)
        {
            int y = 277 + i * 22;
            var state = view.States[i];
            var (shortStatus, color) = state switch
            {
                CleanupState.Running => ("Running", Lavender),
                CleanupState.Completed => ("Done", Active),
                CleanupState.Failed => ("Failed", Color.FromArgb(255, 171, 171)),
                _ => (!view.Running ? "Unconfirmed" : "Queued", Muted),
            };
            using (var dot = new SolidBrush(color)) g.FillEllipse(dot, 92, y + 6, 5, 5);
            Write(g, MemoryActions.Name(view.Steps[i]), 13, FontStyle.Regular, state is null ? Muted : Ink, 104, y);
            using var font = new Font("Segoe UI", 12, FontStyle.Bold, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(color);
            using var align = new StringFormat { Alignment = StringAlignment.Far };
            g.DrawString(shortStatus, font, brush, 569, y, align);
        }
    }

    private static void PaintCleanupDelta(Graphics g, int x, string label, long? before, long? after, bool gainIsPositive = false)
    {
        Write(g, label, 11, FontStyle.Regular, Muted, x, 225);
        bool valid = before is >= 0 && after is >= 0;
        long delta = valid ? after!.Value - before!.Value : 0;
        string reading = !valid ? "—" : delta == 0 ? "No change"
            : (delta < 0 ? "−" : "+") + Nt.FormatBytes((ulong)Math.Abs(delta));
        Write(g, reading, 15, FontStyle.Bold, valid && (gainIsPositive ? delta > 0 : delta < 0) ? Active : Ink, x, 241);
    }
}
