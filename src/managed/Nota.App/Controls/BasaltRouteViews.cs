// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Drag-on modulation of the Nota Basalt card (specs/154): the strip of eight sources under every
// tab, and the wrap around each control a source can be dropped on. A route shows as a dashed ring
// on the knob, ⌥-drag changes its depth, and the control's own menu lists, adds and removes routes.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nota.Application.Displays;
using Nota.Application.Localization;

namespace Nota.App;

/// <summary>A control that takes modulation. <paramref name="control"/> is the knob, bar or number inside it.</summary>
internal sealed class BasaltTarget : Border
{
    public const double NewDepth = 0.35;
    private static readonly double[] Depths = [1, 0.5, 0.25, -0.25, -0.5, -1];

    private readonly BasaltPatch _patch;
    private readonly Control _control;
    private readonly Knob? _knob;
    private readonly Action _changed;
    private readonly ValueGrab _grab;
    private readonly ValueHold _hold = new();
    private readonly MenuFlyout _menu = new();
    private readonly List<Control> _own = [];
    private readonly Border _mark = new()
    {
        Width = 4, Height = 4, IsVisible = false, IsHitTestVisible = false, Background = NotaPalette.Teal,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-6, 0, 0, 0),
    };
    private BasaltRoute[] _routes = [];
    private Point _from;
    private double _depth;
    private int _slot = -1;
    private bool _moved, _over;

    public BasaltTarget(BasaltPatch patch, string id, Control control, Action changed)
    {
        (_patch, _control, _knob, _changed, Id, Target) = (patch, control, control as Knob, changed, id, BasaltRouting.TargetOf(id));
        Background = Brushes.Transparent;
        CornerRadius = NotaRadius.Fine;
        _grab = new ValueGrab(this, () => { _slot = -1; _hold.Close(); });
        // The value entry leaves the right-click to this menu; the window puts the automation items on top.
        control.ContextFlyout = _menu;
        control.AttachedToVisualTree += (_, _) => Fill();
        _menu.Opening += (_, _) => Fill();
        AddHandler(PointerPressedEvent, Pressed, RoutingStrategies.Tunnel);
    }

    public string Id { get; }
    public int Target { get; }

    /// <summary>A source is held over it.</summary>
    public bool Over { set { if (_over == value) return; _over = value; Background = value ? NotaPalette.SurfaceHover : Brushes.Transparent; } }

    /// <summary>Shows what is routed here, after the patch has read its routes.</summary>
    public void Refresh()
    {
        var now = _patch.To(Target).ToArray();
        if (now.AsSpan().SequenceEqual(_routes)) return;
        _routes = now;
        if (_knob is not null) _knob.Depths = now.Select(r => r.Amount).ToArray();
        _mark.IsVisible = now.Length > 0;
        ToolTip.SetTip(this, now.Length == 0 ? null : string.Join("\n", now.Select(r => _patch.SourceName(r.Source) + " " + BasaltPatch.DepthText(r.Amount))));
    }

    /// <summary>Puts the whole cell around the control. A bar or a number has no ring, so a mark in front of
    /// it says that something moves it.</summary>
    public BasaltTarget Around(Control cell)
    {
        Child = _knob is null ? new Panel { Children = { cell, _mark } } : cell;
        return this;
    }

    // ---- depth: ⌥-drag; an ⌥-click still types the value ----------------------------------

    private void Pressed(object? sender, PointerPressedEventArgs e)
    {
        if ((e.KeyModifiers & KeyModifiers.Alt) == 0 || _routes.Length == 0 || e.Source is TextBlock) return;
        if (!_grab.Take(e, () => { _hold.PutBack(); _changed(); })) return;
        var route = _routes[^1];
        (_from, _depth, _slot, _moved) = (e.GetPosition(this), route.Amount, route.Slot, false);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_grab.Held || _slot < 0) return;
        double by = _from.Y - e.GetPosition(this).Y;
        string id = BasaltPatch.DepthId(_slot);
        if (!_moved)
        {
            if (Math.Abs(by) < 3) return;
            _moved = true;
            _hold.Add(_patch.Edit, (_patch.Index(id), id));
        }
        _patch.Set(id, BasaltRouting.AmountValue(Math.Round((_depth + by / 100) * 100) / 100));
        _changed();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_grab.Held) return;
        bool typed = !_moved;
        _grab.LetGo();
        if (typed && ValueEntry.FieldOf(_control) is { } field) ValueEntry.Open(_control, field);
    }

    // ---- the menu -------------------------------------------------------------------------

    private void Fill()
    {
        foreach (var old in _own) _menu.Items.Remove(old);
        _own.Clear();
        _own.AddRange(ValueEntry.MenuItems(_control));
        if (_own.Count > 0) _own.Add(new Separator());
        foreach (var route in _patch.To(Target)) _own.Add(RouteItem(_patch, route, _patch.SourceName(route.Source), _changed));
        var add = MenuKit.Item(Loc.T("device.basalt.add_source"), GlyphKind.Plus);
        for (int s = 1; s < BasaltRouting.Sources; s++)
        {
            int source = s;
            if (s is BasaltRouting.Macro or BasaltRouting.Velocity) add.Items.Add(new Separator());
            add.Items.Add(MenuKit.Item(_patch.SourceName(s), null, () => Connect(source), enabled: _patch.To(Target).All(r => r.Source != source)));
        }
        _own.Add(add);
        foreach (var item in _own) _menu.Items.Add(item);
    }

    public void Connect(int source) { _patch.Add(source, Target, NewDepth); _changed(); }

    /// <summary>One route as a menu line: its other end and depth, with depths to pick and Remove.</summary>
    public static MenuItem RouteItem(BasaltPatch patch, BasaltRoute route, string name, Action changed)
    {
        var item = MenuKit.ValueItem(name, null, BasaltPatch.DepthText(route.Amount));
        foreach (double depth in Depths)
            item.Items.Add(MenuKit.Item(BasaltPatch.DepthText(depth), null, () =>
            {
                patch.Once(BasaltPatch.DepthId(route.Slot), BasaltRouting.AmountValue(depth));
                changed();
            }));
        item.Items.Add(new Separator());
        item.Items.Add(MenuKit.Danger(Loc.T("device.basalt.remove"), GlyphKind.Trash, () => { patch.Remove(route.Slot); changed(); }));
        return item;
    }
}

/// <summary>The four envelopes and four movers. A click opens one, a drag drops it on a control.</summary>
internal sealed class BasaltSourceStrip : Control
{
    private const int Count = 8;
    private readonly BasaltPatch _patch;
    private readonly Action _changed;
    private readonly ValueGrab _grab;
    private readonly double[] _level = new double[Count];
    private readonly Border _ghost;
    private readonly TextBlock _ghostText;
    private Point _from;
    private int _held = -1, _hover = -1, _open = -1;
    private bool _dragging;
    private BasaltTarget? _over;

    public BasaltSourceStrip(BasaltPatch patch, Canvas overlay, Action changed)
    {
        (_patch, _changed) = (patch, changed);
        Height = 24;
        Cursor = new Cursor(StandardCursorType.Hand);
        _ghostText = new TextBlock { FontSize = NotaType.RowLabel, Foreground = NotaPalette.TextPrimary };
        _ghost = new Border
        {
            IsVisible = false, Background = NotaPalette.SurfaceHover, BorderBrush = NotaPalette.Teal, BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 2), Child = _ghostText,
        };
        overlay.Children.Add(_ghost);
        _grab = new ValueGrab(this, Ended);
        ContextRequested += (_, e) => { if (e.TryGetPosition(this, out var at)) { e.Handled = true; Menu(At(at.X)); } };
        ToolTip.SetTip(this, Loc.T("device.basalt.source_tip"));
    }

    /// <summary>A source was clicked: 0–3 the envelopes, 4–7 the movers.</summary>
    public event Action<int>? Picked;

    /// <summary>The one the Motion tab shows, −1 on the other tabs.</summary>
    public int Open { set { if (_open == value) return; _open = value; InvalidateVisual(); } }

    /// <summary>Where the sources are now, 0…1.</summary>
    public void SetLevels(ReadOnlySpan<float> levels)
    {
        bool changed = false;
        for (int i = 0; i < Count; i++)
        {
            double now = i < levels.Length ? Math.Round(Math.Clamp(levels[i], 0, 1) * 64) / 64 : 0;
            changed |= !now.Equals(_level[i]);
            _level[i] = now;
        }
        if (changed) InvalidateVisual();
    }

    private int At(double x) => Math.Clamp((int)(x / Math.Max(1, Bounds.Width) * Count), 0, Count - 1);

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width / Count, h = Bounds.Height;
        for (int i = 0; i < Count; i++)
        {
            var cell = new Rect(i * w, 0, w, h);
            bool on = i == _open;
            ctx.FillRectangle(on ? NotaPalette.SurfaceRaised : i == _hover ? NotaPalette.SurfaceHover : NotaPalette.SurfaceInset, cell);
            if (i > 0) ctx.FillRectangle(NotaPalette.Seam, new Rect(cell.X, 0, 1, h));
            var text = CompDraw.Text(_patch.SourceName(i + 1), on ? NotaPalette.TextPrimary : NotaPalette.TextSecondary, NotaType.RowLabel);
            double x = cell.X + (w - text.Width - 10) / 2;
            ctx.FillRectangle(NotaPalette.Teal, new Rect(x, h / 2 - 3, 6, 6));
            ctx.DrawText(text, new Point(x + 10, (h - text.Height) / 2));
            if (_level[i] > 0) ctx.FillRectangle(NotaPalette.Teal, new Rect(cell.X + 1, h - 2, (w - 1) * _level[i], 2));
        }
        ctx.FillRectangle(NotaPalette.Seam, new Rect(0, 0, Bounds.Width, 1));
    }

    private void Menu(int source)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(MenuKit.Item(Loc.T("device.basalt.edit_source"), GlyphKind.Pencil, () => Picked?.Invoke(source)));
        var routes = _patch.Routes.Where(r => r.Source == source + 1).ToArray();
        if (routes.Length > 0) menu.Items.Add(new Separator());
        foreach (var route in routes) menu.Items.Add(BasaltTarget.RouteItem(_patch, route, _patch.Name(BasaltRouting.Targets[route.Target]), _changed));
        menu.ShowAt(this, showAtPointer: true);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!_grab.Take(e, () => _dragging = false)) return;
        (_from, _held, _dragging) = (e.GetPosition(this), At(e.GetPosition(this).X), false);
        _ghostText.Text = _patch.SourceName(_held + 1);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var at = e.GetPosition(this);
        if (!_grab.Held)
        {
            if (_hover != At(at.X)) { _hover = At(at.X); InvalidateVisual(); }
            return;
        }
        if (!_dragging && Point.Distance(_from, at) < 4) return;
        _dragging = true;
        if (_ghost.Parent is Canvas overlay)
        {
            var p = e.GetPosition(overlay);
            Canvas.SetLeft(_ghost, Math.Clamp(p.X + 10, 0, Math.Max(0, overlay.Bounds.Width - 60)));
            Canvas.SetTop(_ghost, Math.Clamp(p.Y + 8, 0, Math.Max(0, overlay.Bounds.Height - 18)));
            _ghost.IsVisible = true;
            Hold(((overlay.Parent as InputElement)?.InputHitTest(p) as Visual)?.FindAncestorOfType<BasaltTarget>(includeSelf: true));
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_grab.Held) return;
        int source = _held;
        var target = _dragging ? _over : null;
        bool click = !_dragging;
        _grab.LetGo();
        if (click) Picked?.Invoke(source);
        else target?.Connect(source + 1);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover >= 0) { _hover = -1; InvalidateVisual(); }
    }

    private void Hold(BasaltTarget? target)
    {
        if (ReferenceEquals(target, _over)) return;
        if (_over is { } was) was.Over = false;
        _over = target;
        if (target is not null) target.Over = true;
    }

    private void Ended()
    {
        Hold(null);
        _ghost.IsVisible = false;
        (_held, _dragging) = (-1, false);
    }
}
