// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The custom-drawn views of the Nota Pump card (specs/152): the graph (one bar of the sound with
// the volume over it; drag it to bend the recovery) and the picker of the sixteen curves. They
// draw what the card hands them and own no engine state; edits go out through events.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Displays;
using Nota.Application.Localization;

namespace Nota.App;

// One bar (two beats on the S card, following the playhead): the output's peaks in grey, the hits
// in teal, the volume in orange. In Beat the volume is the curve itself, so it shows before a note
// plays; from hits it is what the engine applied. A vertical drag moves Slope.
internal sealed class PumpGraph : Control, IValueHandles
{
    private const double Top = 8, AxisH = 14, PxForFull = 140;
    private float[] _out = [], _gain = [], _hit = [];
    private int _bins, _curve;
    private double _slope, _mix = 1, _length = 1, _bar = 4, _pos;
    private bool _audio, _playing, _dragging, _fine;
    private double _startY, _startValue;

    public bool Compact { get; init; }
    public event Action? GestureBegin;
    public event Action? GestureEnd;
    public event Action<double>? Changed;   // Slope, −100…100
    public event Action? Reset;

    public PumpGraph()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
    }

    public void SetCurve(int curve, double slope, double mix, double lengthBeats, bool audio)
    {
        _curve = curve; _mix = mix; _length = lengthBeats; _audio = audio;
        if (!_dragging) _slope = slope;
        InvalidateVisual();
    }

    /// <summary>One bar of history, a value per place in the bar: output peak, lowest gain, hit.</summary>
    public void SetBar(float[] output, float[] gain, float[] hit, int bins, double barBeats, double position, bool playing)
    {
        _out = output; _gain = gain; _hit = hit; _bins = bins; _pos = position; _playing = playing;
        _bar = barBeats > 0 ? barBeats : 4;
        InvalidateVisual();
    }

    /// <summary>The volume drawn at <paramref name="beat"/> of the bar.</summary>
    public double GainAt(double beat)
    {
        if (_audio)
            return _bins > 0 ? _gain[Math.Clamp((int)(beat / _bar * _bins), 0, _bins - 1)] : 1;
        double t = beat / _length;
        return 1 - _mix * (1 - PumpCurves.Gain(_curve, t - Math.Floor(t), _slope));
    }

    public int HandleAt(Point p) => 0;
    public Rect HandleRect(int handle) => ValueEntry.Near(new Point(Bounds.Width / 2, 14), Bounds.Size);

    private static bool Fine(PointerEventArgs e) => (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pt = e.GetCurrentPoint(this);
        if (!pt.Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (e.ClickCount == 2) { Reset?.Invoke(); return; }
        _dragging = true;
        _startY = pt.Position.Y;
        _startValue = _slope;
        _fine = Fine(e);
        GestureBegin?.Invoke();
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        double y = e.GetPosition(this).Y;
        bool fine = Fine(e);
        if (fine != _fine) { _startValue = _slope; _startY = y; _fine = fine; }
        double v = Math.Clamp(_startValue + (_startY - y) * 200 / PxForFull * (fine ? 0.1 : 1), -100, 100);
        if (Math.Abs(v - _slope) < 1e-6) return;
        _slope = v;
        Changed?.Invoke(v);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        EndDrag();
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        EndDrag();
        base.OnPointerCaptureLost(e);
    }

    private void EndDrag()
    {
        if (!_dragging) return;
        _dragging = false;
        GestureEnd?.Invoke();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 30 || h < 30) return;
        NotaGraph.Window(ctx, new Rect(0, 0, w, h));
        double span = Compact ? Math.Min(_bar, Math.Max(2, _length)) : _bar;
        double start = Compact ? Math.Min(Math.Floor(_pos * _bar / span) * span, _bar - span) : 0;
        double bottom = h - AxisH, mid = (Top + bottom) / 2;
        double X(double beat) => (beat - start) / span * w;
        double Y(double gain) => bottom - gain * (bottom - Top);

        for (int b = (int)Math.Ceiling(start); b < start + span; b++)
        {
            if (b > start) ctx.DrawLine(NotaGraph.GridPen, new Point(X(b), 0), new Point(X(b), bottom));
            ctx.DrawText(NotaGraph.AxisText(NotaNum.F($"1.{b + 1}")), new Point(X(b) + 4, bottom + 2));
        }
        ctx.DrawLine(NotaGraph.GridPen, new Point(0, bottom), new Point(w, bottom));

        float peak = 0;
        for (int i = 0; i < _bins; i++) peak = Math.Max(peak, _out[i]);
        bool has = peak > 1e-5f;
        int cols = Math.Max(2, (int)w);
        (int From, int To) Bins(int c)
        {
            int a = Math.Clamp((int)((start + c * span / cols) / _bar * _bins), 0, _bins - 1);
            return (a, Math.Clamp((int)((start + (c + 1) * span / cols) / _bar * _bins), a + 1, _bins));
        }
        if (has)
        {
            var wave = new Pen(NotaPalette.TextDisabled, 1);
            for (int c = 0; c < cols; c++)
            {
                float v = 0;
                for (var (k, to) = Bins(c); k < to; k++) v = Math.Max(v, _out[k]);
                double a = v / peak * (bottom - Top) / 2 * 0.92;
                ctx.DrawLine(wave, new Point(c + 0.5, mid - a), new Point(c + 0.5, mid + a + 0.5));
            }
        }
        if (_audio)
            for (int k = 0; k < _bins; k++)
            {
                double x = X((double)k / _bins * _bar) + 1;
                if (_hit[k] > 0.5f && x >= 0 && x <= w) ctx.DrawLine(new Pen(NotaPalette.Teal, 1.5), new Point(x, Top), new Point(x, bottom));
            }

        var pts = new List<Point>(cols * 2);
        for (int c = 0; c <= cols * 2; c++)
            pts.Add(new Point(c * 0.5, Y(GainAt(Math.Min(start + span - 1e-6, start + c * span / (cols * 2))))));
        CompDraw.Polyline(ctx, new Pen(NotaPalette.Accent, 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), pts);

        double at = X(_pos * _bar);
        if (_playing && at >= 0 && at <= w) ctx.DrawLine(new Pen(NotaPalette.TextPrimary, 1), new Point(at, 0), new Point(at, bottom));
        if (!has)
        {
            var ft = CompDraw.Text(Loc.T("device.pump.no_input"), NotaPalette.TextTertiary, NotaGraph.AxisSize);
            ctx.DrawText(ft, new Point(w - ft.Width - 5, bottom + 2));
        }
    }
}

// The sixteen curves as small pictures; a click picks one, hovering names it.
internal sealed class PumpCurvePicker : Control
{
    private const double Gap = 2;
    private int _picked, _hover = -1;

    public PumpCurvePicker(int columns)
    {
        Columns = columns;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public int Columns { get; }
    public int Rows => PumpCurves.Count / Columns;
    public Func<int, string> NameOf { get; init; } = _ => "";
    public event Action<int>? Picked;

    public int Selected
    {
        get => _picked;
        set { if (_picked == value) return; _picked = value; InvalidateVisual(); }
    }

    public Rect Cell(int i)
    {
        double cw = (Bounds.Width - Gap * (Columns - 1)) / Columns, ch = (Bounds.Height - Gap * (Rows - 1)) / Rows;
        return new Rect(i % Columns * (cw + Gap), i / Columns * (ch + Gap), cw, ch);
    }

    private int At(Point p)
    {
        for (int i = 0; i < PumpCurves.Count; i++) if (Cell(i).Contains(p)) return i;
        return -1;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (At(e.GetPosition(this)) is >= 0 and var i) { Selected = i; Picked?.Invoke(i); }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        int i = At(e.GetPosition(this));
        if (i == _hover) return;
        _hover = i;
        ToolTip.SetTip(this, i < 0 ? null : NameOf(i));
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = -1;
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width < 40 || Bounds.Height < 8) return;
        for (int i = 0; i < PumpCurves.Count; i++)
        {
            var r = Cell(i);
            bool on = i == _picked;
            ctx.DrawRectangle(on ? NotaPalette.AccentSoft : i == _hover ? NotaPalette.SurfaceInset : NotaPalette.BgSunken, null, r, NotaRadius.CellValue, NotaRadius.CellValue);
            var pts = new List<Point>(41);
            for (int k = 0; k <= 40; k++)
                pts.Add(new Point(r.X + 3 + (r.Width - 6) * k / 40, r.Bottom - 4 - (r.Height - 8) * PumpCurves.Gain(i, k / 40.0)));
            CompDraw.Polyline(ctx, new Pen(on ? NotaPalette.AccentBright : NotaPalette.TextTertiary, 1.4, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), pts);
        }
    }
}
