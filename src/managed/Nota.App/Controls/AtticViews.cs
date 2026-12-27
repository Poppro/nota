// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The custom-drawn views of the Nota Attic card (specs/153): the tape (the last seconds of the sound
// with its pitch over them) and the button that is held to stop it.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Displays;
using Nota.Application.Localization;

namespace Nota.App;

// The output's peaks in grey, so a dropout shows as a hole, and the pitch in orange on a ±80 cent
// scale. The pitch is worked out from the settings, so it answers a knob before anything plays.
internal sealed class AtticGraph : Control
{
    public const double Seconds = 6.4;
    private const double Range = 80, Edge = 6;
    private float[] _peaks = [];
    private int _offset, _count;
    private double _now = Seconds;
    private AtticMotion _motion;

    public bool Compact { get; init; }

    public AtticGraph() => ClipToBounds = true;

    public void SetMotion(AtticMotion motion)
    {
        _motion = motion;
        InvalidateVisual();
    }

    /// <summary>Output peaks oldest → newest over <see cref="Seconds"/>, and the tape's time at the newest.</summary>
    public void SetSound(float[] source, int offset, int count, double now)
    {
        _peaks = source; _offset = offset; _count = count;
        _now = now;
        InvalidateVisual();
    }

    /// <summary>The pitch drawn at a place 0…1 across the graph.</summary>
    public double CentsAt(double place) => _motion.Cents(Math.Max(_now, Seconds) - Seconds * (1 - place));

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 40 || h < 30) return;
        NotaGraph.Window(ctx, new Rect(0, 0, w, h));
        double right = w - (Compact ? 22 : 28), mid = h / 2;
        double Y(double cents) => mid - Math.Clamp(cents, -Range, Range) / Range * (mid - Edge);
        foreach (double c in new[] { 50.0, 0, -50 })
        {
            ctx.DrawLine(NotaGraph.GridPen, new Point(0, Y(c)), new Point(right, Y(c)));
            var ft = NotaGraph.AxisText(c > 0 ? NotaNum.F($"+{c:0}") : c < 0 ? NotaNum.F($"−{-c:0}") : "0\u2009ct");
            ctx.DrawText(ft, new Point(w - 4 - ft.Width, Y(c) - ft.Height / 2));
        }

        float peak = 0;
        for (int i = 0; i < _count; i++) peak = Math.Max(peak, _peaks[_offset + i]);
        bool has = peak > 1e-5f;
        int cols = Math.Max(2, (int)right);
        if (has)
        {
            var wave = new Pen(NotaPalette.TextDisabled, 1);
            for (int c = 0; c < cols; c++)
            {
                int a = (int)((long)c * _count / cols), b = Math.Max(a + 1, (int)((long)(c + 1) * _count / cols));
                float v = 0;
                for (int k = a; k < b && k < _count; k++) v = Math.Max(v, _peaks[_offset + k]);
                double half = v / peak * (mid - Edge - 3);
                ctx.DrawLine(wave, new Point(c + 0.5, mid - half), new Point(c + 0.5, mid + half + 0.5));
            }
        }

        var pts = new List<Point>(cols * 2 + 1);
        for (int c = 0; c <= cols * 2; c++) pts.Add(new Point(c * 0.5, Y(CentsAt(c / (cols * 2.0)))));
        CompDraw.Polyline(ctx, new Pen(NotaPalette.Accent, 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), pts);
        if (!has)
        {
            var ft = CompDraw.Text(Loc.T("device.attic.no_input"), NotaPalette.TextTertiary, NotaGraph.AxisSize);
            ctx.DrawText(ft, new Point(6, h - ft.Height - 3));
        }
    }
}

// Works only while it is held: pressed → true, let go → false.
internal sealed class HoldButton : Border
{
    private readonly TextBlock _text;
    private bool _held;

    public HoldButton(string label)
    {
        _text = new TextBlock { Text = label, FontSize = NotaType.RowLabel, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        Child = _text;
        Height = 18;
        CornerRadius = NotaRadius.Cell;
        Cursor = new Cursor(StandardCursorType.Hand);
        Show(false);
    }

    public event Action<bool>? Held;

    /// <summary>Follows the parameter: it can be held from a controller or by automation too.</summary>
    public void Show(bool on)
    {
        Background = on ? NotaPalette.Accent : NotaPalette.BgSunken;
        _text.Foreground = on ? NotaPalette.InkOn(NotaPalette.Accent) : NotaPalette.TextStrong;
    }

    private void Set(bool held)
    {
        if (_held == held) return;
        _held = held;
        Show(held);
        Held?.Invoke(held);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Pointer.Capture(this);
        e.Handled = true;
        Set(true);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        Set(false);
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Set(false);
    }

    // The card went away under a held button: the tape must not stay stopped.
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Set(false);
        base.OnDetachedFromVisualTree(e);
    }
}
