// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// How the value controls draw in the Live look (docs/LIVE-WORKSPACE.md): a value box filled from
// the left, a ring with its needle, a triangle beside the meter, and the dB scale. Only the
// painting differs — the controls (MiniFader, PanBar, PanKnob, VFader, MeterBar) ask LiveDraw.On
// in their Render, so drags, typing and automation marks stay the same in every look.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Nota.Application;

namespace Nota.App;

internal static class LiveDraw
{
    public static bool On => NotaThemeService.Look == Look.Live;

    private static readonly IPen BoxEdge = new Pen(LivePaint.BoxEdge, 1);
    private static readonly IPen RingPen = new Pen(LivePaint.Ring, 2);
    private static readonly IPen ValuePen = new Pen(LivePaint.Value, 2);
    private static readonly IPen CuePen = new Pen(LivePaint.Cue, 2);
    private static readonly IPen Needle = new Pen(LivePaint.Handle, 2);
    private static readonly IPen TickPen = new Pen(LivePaint.Ring, 1);

    /// <summary>A value box: the span from..to (0..1) filled, the value written in the middle.
    /// Returns where the text stands.</summary>
    public static Rect Box(DrawingContext ctx, Rect r, double from, double to, string? text, Visual owner, bool cue = false)
    {
        ctx.DrawRectangle(LivePaint.Box, BoxEdge, r.Deflate(0.5));
        var inner = r.Deflate(1);
        double x0 = inner.X + Math.Clamp(Math.Min(from, to), 0, 1) * inner.Width, x1 = inner.X + Math.Clamp(Math.Max(from, to), 0, 1) * inner.Width;
        if (x1 - x0 > 0.5) ctx.FillRectangle(cue ? LivePaint.Cue : LivePaint.Fill, new Rect(x0, inner.Y, x1 - x0, inner.Height));
        if (text is null || r.Height < 11) return default;
        var ft = new NotaFormattedText(text, NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Sans, 10, NotaPalette.TextPrimary, owner)
        { MaxTextWidth = Math.Max(4, r.Width - 6), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        double tx = r.X + (r.Width - ft.Width) / 2;
        ctx.DrawText(ft, new Point(tx, r.Y + (r.Height - ft.Height) / 2));
        return new Rect(tx, r.Y, ft.Width, r.Height);
    }

    /// <summary>A knob: an open ring, its turn from the centre in colour, the needle, and a mark at noon.</summary>
    public static void Knob(DrawingContext ctx, Size size, double bipolar, bool cue = false)
    {
        double r = Math.Min(size.Width, size.Height - 3) / 2 - 1.5;
        var c = new Point(size.Width / 2, size.Height - r - 1.5);
        const double sweep = 140;
        ctx.DrawGeometry(null, RingPen, Arc(c, r, -sweep, sweep));
        if (Math.Abs(bipolar) > 0.004)
            ctx.DrawGeometry(null, cue ? CuePen : ValuePen, Arc(c, r, Math.Min(0, bipolar) * sweep, Math.Max(0, bipolar) * sweep));
        double a = bipolar * sweep * Math.PI / 180;
        ctx.DrawLine(Needle, new Point(c.X, c.Y), new Point(c.X + Math.Sin(a) * r, c.Y - Math.Cos(a) * r));
        Triangle(ctx, new Point(c.X - 3, c.Y - r - 3.5), new Point(c.X + 3, c.Y - r - 3.5), new Point(c.X, c.Y - r), LivePaint.Handle);
    }

    private static StreamGeometry Arc(Point c, double r, double fromDeg, double toDeg)
    {
        Point At(double deg) { double a = deg * Math.PI / 180; return new Point(c.X + Math.Sin(a) * r, c.Y - Math.Cos(a) * r); }
        var g = new StreamGeometry();
        using var gc = g.Open();
        gc.BeginFigure(At(fromDeg), false);
        gc.ArcTo(At(toDeg), new Size(r, r), 0, toDeg - fromDeg > 180, SweepDirection.Clockwise);
        gc.EndFigure(false);
        return g;
    }

    public static void Triangle(DrawingContext ctx, Point a, Point b, Point c, IBrush fill)
    {
        var g = new StreamGeometry();
        using (var gc = g.Open()) { gc.BeginFigure(a, true); gc.LineTo(b); gc.LineTo(c); gc.EndFigure(true); }
        ctx.DrawGeometry(fill, null, g);
    }

    // ---- the fader's travel: the meter's own dB scale, so the triangle points at its gain ----

    private const double Silence = 0.001;   // −60 dB: the scale's floor reads as −∞

    /// <summary>Where a gain stands on the scale, 0 (bottom) to 1.</summary>
    public static double Travel(double gain) => gain <= Silence ? 0 : MeterScale.NormDb(AudioMath.LinToDb(gain));

    public static double GainAt(double travel)
        => travel <= 0 ? 0 : Math.Pow(10, (MeterScale.FloorDb + travel * (MeterScale.CeilDb - MeterScale.FloorDb)) / 20);

    /// <summary>The fader: a triangle pointing at the meter, with the scale's ticks beside it.</summary>
    public static void Fader(DrawingContext ctx, Size size, double gain)
    {
        double w = size.Width, h = size.Height;
        for (int db = 6; db >= -60; db -= 6)
        {
            double y = Math.Round((1 - MeterScale.NormDb(db)) * (h - 1)) + 0.5;
            ctx.DrawLine(TickPen, new Point(w - (db == 0 ? 4 : 3), y), new Point(w, y));
        }
        double at = (1 - Travel(gain)) * h;
        Triangle(ctx, new Point(w - 14, at - 6), new Point(w - 14, at + 6), new Point(w - 4, at), LivePaint.Handle);
    }
}

/// <summary>The dB numbers right of a Live-look meter.</summary>
internal sealed class LiveScale : Control
{
    public const double W = 17;
    private static readonly int[] Marks = [0, 12, 24, 36, 48];

    public LiveScale() { Width = W; IsHitTestVisible = false; }

    public override void Render(DrawingContext ctx)
    {
        double h = Bounds.Height;
        foreach (int db in Marks)
        {
            var ft = new NotaFormattedText(db.ToString(NotaNum.Culture), NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Sans, 9.5, NotaPalette.TextSecondary, this);
            ctx.DrawText(ft, new Point(3, (1 - MeterScale.NormDb(-db)) * h - ft.Height / 2));
        }
    }
}
