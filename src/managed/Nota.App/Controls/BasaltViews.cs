// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The custom-drawn views of the Nota Basalt card (specs/154): the wavetable of an oscillator, a
// filter's response, an envelope and a mover. All but the first are edited with the hand.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Displays;
using Nota.Application.Localization;

namespace Nota.App;

/// <summary>A graph over Basalt's parameters: drawn again only when one it shows has changed.</summary>
internal abstract class BasaltGraph : Control
{
    private readonly DrawnFrom<string> _drawn;
    protected readonly BasaltPatch Patch;

    protected BasaltGraph(BasaltPatch patch)
    {
        Patch = patch;
        _drawn = new DrawnFrom<string>(patch.Get);
        ClipToBounds = true;
    }

    protected float Get(string id) => _drawn.Get(id);
    protected int Pick(string id, int count) => Math.Clamp((int)Math.Round(Get(id) * (count - 1)), 0, count - 1);
    protected static IPen Line(IBrush ink, double width = 1.7) => new Pen(ink, width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    public void Refresh() { if (_drawn.Changed()) InvalidateVisual(); }

    public sealed override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 20 || h < 16) return;
        using (_drawn.Drawing()) NotaGraph.Window(ctx, new Rect(0, 0, w, h), () => Draw(ctx, w, h));
    }

    protected abstract void Draw(DrawingContext ctx, double w, double h);

    protected static void Curve(DrawingContext ctx, IPen pen, int count, Func<double, Point> at)
    {
        var points = new List<Point>(count + 1);
        for (int i = 0; i <= count; i++) points.Add(at((double)i / count));
        CompDraw.Polyline(ctx, pen, points);
    }
}

// The whole table, stacked from the first position to the last, with the one in use on top.
internal sealed class BasaltWaveView(BasaltPatch patch, int osc) : BasaltGraph(patch)
{
    private readonly string _o = NotaNum.F($"o{osc + 1}");

    protected override void Draw(DrawingContext ctx, double w, double h)
    {
        int table = Pick(_o + "table", BasaltShapes.Tables), mode = Pick(_o + "mode", 3);
        double shape = Get(_o + "shape"), position = Get(_o + "pos");
        const double lift = 8;
        void Wave(double at, IPen pen) => Curve(ctx, pen, 110, t => new Point(5 + t * (w - 23) + at * lift * 1.6,
            h / 2 + lift / 2 - at * lift - BasaltShapes.Wave(table, mode, Math.Min(t, 0.9999), at, shape) * (h / 2 - lift / 2 - 4)));
        var back = new Pen(NotaPalette.GraphBorder, 1);
        for (int g = 4; g >= 0; g--) Wave(g / 4.0, back);
        Wave(position, Line(Get(_o + "level") > 0.004f ? NotaPalette.Accent : NotaPalette.TextDisabled));
    }
}

// What a filter lets through. Drag sideways for the cutoff, up for the resonance.
internal sealed class BasaltFilterView : BasaltGraph
{
    private readonly string _f;
    private readonly ValueGrab _grab;
    private readonly ValueHold _hold = new();
    private Point _from;
    private double _cut, _reso;

    public BasaltFilterView(BasaltPatch patch, int filter) : base(patch)
    {
        _f = NotaNum.F($"f{filter + 1}");
        _grab = new ValueGrab(this, _hold.Close);
        Cursor = new Cursor(StandardCursorType.SizeAll);
    }

    protected override void Draw(DrawingContext ctx, double w, double h)
    {
        int type = Pick(_f + "type", 5);
        double cutoff = Get(_f + "cut"), resonance = Get(_f + "reso"), zero = h * 0.36;
        ctx.DrawLine(NotaGraph.GridPen, new Point(0, zero), new Point(w, zero));
        foreach (double hz in new[] { 100.0, 1000, 10000 })
        {
            double x = Math.Log2(hz / 30) / 9.3 * w;
            ctx.DrawLine(NotaGraph.GridPen, new Point(x, 0), new Point(x, h));
        }
        Curve(ctx, Line(NotaPalette.Accent), (int)Math.Max(60, w), t => new Point(t * w, Math.Clamp(
            zero - 20 * Math.Log10(BasaltShapes.FilterGain(type, BasaltShapes.CutoffHz(t), cutoff, resonance) + 1e-6) * h / 70, 3, h + 9)));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!_grab.Take(e, () => { _hold.PutBack(); Refresh(); })) return;
        _from = e.GetPosition(this);
        (_cut, _reso) = (Patch.Get(_f + "cut"), Patch.Get(_f + "reso"));
        _hold.Add(Patch.Edit, (Patch.Index(_f + "cut"), _f + "cut"), (Patch.Index(_f + "reso"), _f + "reso"));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_grab.Held) return;
        var by = e.GetPosition(this) - _from;
        Patch.Set(_f + "cut", _cut + by.X / Math.Max(40, Bounds.Width));
        Patch.Set(_f + "reso", _reso - by.Y / Math.Max(40, Bounds.Height));
        Refresh();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _grab.LetGo(); }
}

// An envelope from the key's press to silence; the dashed line is where the key is let go. Its three
// points are dragged: the peak, the sustain with the decay, the end.
internal sealed class BasaltEnvView : BasaltGraph
{
    private const double Top = 7, Foot = 6;
    private readonly string _e;
    private readonly ValueGrab _grab;
    private readonly ValueHold _hold = new();
    private int _node = -1;
    private double _scale; // seconds the graph spans, kept while the hand is on it

    public BasaltEnvView(BasaltPatch patch, int envelope) : base(patch)
    {
        _e = NotaNum.F($"e{envelope + 1}");
        _grab = new ValueGrab(this, () => { _node = -1; _hold.Close(); InvalidateVisual(); });
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    private (double A, double D, double S, double R) Times(Func<string, float> get) =>
        (BasaltShapes.Seconds(get(_e + "a")), BasaltShapes.Seconds(get(_e + "d")), get(_e + "s"), BasaltShapes.Seconds(get(_e + "r")));
    private double Span((double A, double D, double S, double R) t) => _node >= 0 ? _scale : t.A + t.D * 1.2 + t.R + 0.15;

    private Point[] Nodes((double A, double D, double S, double R) t, double w, double h)
    {
        double span = Span(t), floor = h - Foot, tall = h - Foot - Top, held = t.A + t.D * 1.2 + 0.15;
        return [new(t.A / span * w, Top), new((t.A + t.D) / span * w, floor - t.S * tall), new((held + t.R) / span * w, floor)];
    }

    protected override void Draw(DrawingContext ctx, double w, double h)
    {
        var t = Times(Get);
        bool loop = Get(_e + "loop") >= 0.5f;
        double span = Span(t), held = t.A + t.D * 1.2 + 0.15, x = held / span * w;
        ctx.DrawLine(new Pen(NotaPalette.GraphBorder, 1, new DashStyle([2, 3], 0)), new Point(x, 0), new Point(x, h));
        Curve(ctx, Line(NotaPalette.Accent, 1.8), (int)Math.Max(120, w), k => new Point(k * w,
            h - Foot - BasaltShapes.Envelope(t.A, t.D, t.S, t.R, loop, k * span, held) * (h - Foot - Top)));
        var nodes = Nodes(t, w, h);
        for (int i = 0; i < nodes.Length; i++) NotaGraph.Node(ctx, new Point(Math.Clamp(nodes[i].X, 4, w - 4), nodes[i].Y), i == _node);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!_grab.Take(e, () => { _hold.PutBack(); InvalidateVisual(); })) return;
        var t = Times(Patch.Get);
        var at = e.GetPosition(this);
        var nodes = Nodes(t, Bounds.Width, Bounds.Height);
        double Far(int i) => Math.Abs(nodes[i].X - at.X) + Math.Abs(nodes[i].Y - at.Y) * 0.5;
        int node = Enumerable.Range(0, 3).MinBy(Far);
        _scale = Span(t);
        _node = node;
        (int, string) P(string f) => (Patch.Index(_e + f), _e + f);
        if (node == 0) _hold.Add(Patch.Edit, P("a"));
        else if (node == 1) _hold.Add(Patch.Edit, P("d"), P("s"));
        else _hold.Add(Patch.Edit, P("r"));
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_node < 0) return;
        var t = Times(Patch.Get);
        var at = e.GetPosition(this);
        double seconds = Math.Clamp(at.X / Math.Max(1, Bounds.Width), 0, 1.5) * _scale;
        if (_node == 0) Patch.Set(_e + "a", BasaltShapes.FromSeconds(seconds));
        else if (_node == 1)
        {
            Patch.Set(_e + "d", BasaltShapes.FromSeconds(seconds - t.A));
            Patch.Set(_e + "s", (Bounds.Height - Foot - at.Y) / (Bounds.Height - Foot - Top));
        }
        else Patch.Set(_e + "r", BasaltShapes.FromSeconds(seconds - (t.A + t.D * 1.2 + 0.15)));
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _grab.LetGo(); }
}

// A mover: two cycles of its LFO, its sixteen steps (drawn with the hand), or its sixteen phrase
// shapes (a click takes the next one, a right-click lists them), with the place in the song.
internal sealed class BasaltMoverView : BasaltGraph
{
    public static readonly string[] ShapeNames = ["Hold", "Fall", "Rise", "Bump", "Pluck", "Gate", "Rest"];
    private readonly string _m;
    private readonly ValueGrab _grab;
    private readonly ValueHold _hold = new();
    private readonly HashSet<int> _touched = [];
    private double _beat = double.NaN;
    private bool _grouped;

    public BasaltMoverView(BasaltPatch patch, int mover) : base(patch)
    {
        _m = NotaNum.F($"m{mover + 1}");
        _grab = new ValueGrab(this, () =>
        {
            _hold.Close();
            _touched.Clear();
            if (_grouped) Patch.Edit.Instrument?.History.EndGroup();
            _grouped = false;
        });
        ContextRequested += (_, e) =>
        {
            if (Kind != 2 || !e.TryGetPosition(this, out var at)) return;
            e.Handled = true;
            int step = StepAt(at.X), now = Patch.Pick(ShapeId(step), BasaltShapes.Shapes);
            var menu = new MenuFlyout();
            for (int i = 0; i < ShapeNames.Length; i++)
            {
                int shape = i;
                var item = new MenuItem { Header = ShapeNames[i], ToggleType = MenuItemToggleType.Radio, IsChecked = i == now };
                item.Click += (_, _) => { Patch.Once(ShapeId(step), shape / (BasaltShapes.Shapes - 1.0)); Refresh(); };
                menu.Items.Add(item);
            }
            menu.ShowAt(this, showAtPointer: true);
        };
    }

    private int Kind => Patch.Pick(_m + "kind", 3);
    private string StepId(int step) => NotaNum.F($"{_m}s{step + 1}");
    private string ShapeId(int step) => NotaNum.F($"{_m}p{step + 1}");
    private int StepAt(double x) => Math.Clamp((int)(x / Math.Max(1, Bounds.Width) * BasaltShapes.Steps), 0, BasaltShapes.Steps - 1);

    /// <summary>The place in the song in beats, or NaN when nothing plays.</summary>
    public void SetBeat(double beat)
    {
        if (_beat.Equals(beat)) return;
        _beat = beat;
        InvalidateVisual();
    }

    protected override void Draw(DrawingContext ctx, double w, double h)
    {
        int kind = Pick(_m + "kind", 3);
        double beats = BasaltShapes.RateBeats[Pick(_m + "rate", 5)], cell = w / BasaltShapes.Steps, tall = h - 13;
        for (int i = 1; i < 4; i++) ctx.DrawLine(NotaGraph.GridPen, new Point(i * w / 4, 0), new Point(i * w / 4, h));
        var pen = Line(NotaPalette.Accent, 1.8);
        if (kind == 0)
        {
            double blend = Get(_m + "blend");
            Curve(ctx, pen, (int)Math.Max(160, w), t => new Point(t * w, h - 6 - BasaltShapes.Lfo(blend, Math.Min(t * 2, 1.9999)) * tall));
        }
        else
            for (int s = 0; s < BasaltShapes.Steps; s++)
            {
                double x = s * cell;
                if (kind == 1)
                {
                    double bar = Get(StepId(s)) * (h - 8);
                    ctx.FillRectangle(NotaPalette.AccentSoft, new Rect(x + 2, h - 4 - bar, cell - 4, bar));
                    ctx.FillRectangle(NotaPalette.Accent, new Rect(x + 2, h - 5 - bar, cell - 4, 2));
                    continue;
                }
                int shape = Pick(ShapeId(s), BasaltShapes.Shapes);
                Curve(ctx, shape == 6 ? Line(NotaPalette.TextDisabled) : pen, 24,
                    t => new Point(x + 2 + t * (cell - 4), h - 6 - BasaltShapes.Phrase(shape, Math.Min(t, 0.999)) * tall));
            }
        if (double.IsNaN(_beat)) return;
        double span = BasaltShapes.Span(kind, beats), at = (_beat / span - Math.Floor(_beat / span)) * w;
        ctx.DrawLine(new Pen(NotaPalette.TextPrimary, 1), new Point(at, 0), new Point(at, h));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        int kind = Kind;
        if (kind == 0 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var at = e.GetPosition(this);
        if (kind == 2)
        {
            string id = ShapeId(StepAt(at.X));
            Patch.Once(id, (Patch.Pick(id, BasaltShapes.Shapes) + 1) % BasaltShapes.Shapes / (BasaltShapes.Shapes - 1.0));
            Refresh();
            e.Handled = true;
            return;
        }
        if (!_grab.Take(e, () => { _hold.PutBack(); Refresh(); })) return;
        Patch.Edit.Instrument?.History.BeginGroup();
        _grouped = true;
        Paint(at);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_grab.Held) Paint(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _grab.LetGo(); }

    private void Paint(Point at)
    {
        int step = StepAt(at.X);
        string id = StepId(step);
        if (_touched.Add(step)) _hold.Add(Patch.Edit, (Patch.Index(id), id));
        Patch.Set(id, Math.Round((Bounds.Height - 4 - at.Y) / Math.Max(1, Bounds.Height - 8) * 100) / 100);
        Refresh();
    }
}
