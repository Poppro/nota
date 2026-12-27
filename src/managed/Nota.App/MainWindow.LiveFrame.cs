// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The window in the Live look (docs/LIVE-WORKSPACE.md): the bars and the gutters between the
// panels are one darker frame, the panels stand on it with rounded corners, and the main view
// is outlined. The panels themselves are not re-hosted: they get margins, and one overlay that
// takes no clicks paints the corners and the outline over them.

using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Nota.App;

public partial class MainWindow
{
    private const double LiveGutter = 5, LivePanelRadius = 4;

    /// <summary>The room between two docked panels: a seam, or the Live look's gutter.</summary>
    private double _gutter = 1;
    private PanelFrames? _panelFrames;

    private void ApplyLiveFrame(bool live)
    {
        _gutter = live ? LiveGutter : 1;
        void Ground(Control c, AvaloniaProperty p, string own)
        {
            if (live) c.SetValue(p, LivePaint.Frame); else c.BindResource(p, own);
        }
        Ground(TitleBar, Border.BackgroundProperty, "Brush.BgApp");
        Ground(MenuBarRow, Border.BackgroundProperty, "Brush.BgApp");
        Ground(StatusBar, Border.BackgroundProperty, "Brush.SurfaceDeep");
        Ground(WorkGrid, Panel.BackgroundProperty, "Brush.Seam");
        Ground(BodyGrid, Panel.BackgroundProperty, "Brush.Seam");
        TitleBar.BorderThickness = new Thickness(0, 0, 0, live ? 0 : 1);
        StatusBar.BorderThickness = new Thickness(0, live ? 0 : 1, 0, 0);
        StatusBar.Height = live ? 27 : 22;
        StatusBar.Padding = new Thickness(live ? LiveGutter : 16, 0);
        StatusField.Margin = live ? new Thickness(0, 4, 8, 4) : default;
        StatusField.Padding = new Thickness(live ? 8 : 0, 0);
        StatusField.CornerRadius = new CornerRadius(live ? LivePanelRadius : 0);
        StatusField.Background = live ? NotaPalette.Panel : null;
        DetailToolbar.Height = live ? 24 : 32;
        Ground(DetailToolbar, Border.BackgroundProperty, "Brush.SurfaceDeep");
        if (live) DetailToolbar.Background = NotaPalette.Panel;
        WorkGrid.Margin = live ? new Thickness(LiveGutter, 0, LiveGutter, 0) : default;
        MixerPanel.Margin = DetailPanel.Margin = ControllerPanel.Margin = new Thickness(0, _gutter, 0, 0);
        Body.ApplySide();

        if (live && _panelFrames is null)
        {
            _panelFrames = new PanelFrames([MainContent, Browser, MixerPanel, DetailPanel, ControllerPanel]) { ZIndex = 5 };
            Grid.SetColumnSpan(_panelFrames, 3);
            Grid.SetRowSpan(_panelFrames, 12);   // however many rows the bottom panels make
            BodyGrid.Children.Add(_panelFrames);
        }
        else if (!live && _panelFrames is not null)
        {
            BodyGrid.Children.Remove(_panelFrames);
            _panelFrames = null;
        }
    }

    /// <summary>The rounded corners of the panels, and the outline of the first one.</summary>
    private sealed class PanelFrames : Control
    {
        private static readonly IPen Outline = new Pen(LivePaint.Outline, 1.5);
        private readonly Control[] _panels;
        private Rect[] _at = [];

        public PanelFrames(Control[] panels)
        {
            _panels = panels;
            IsHitTestVisible = false;
            LayoutUpdated += (_, _) =>
            {
                var now = _panels.Select(Place).ToArray();
                if (now.SequenceEqual(_at)) return;
                _at = now;
                InvalidateVisual();
            };
        }

        private Rect Place(Control p)
            => p.IsEffectivelyVisible && p.Bounds.Width > 0 && p.TranslatePoint(default, this) is { } at ? new Rect(at, p.Bounds.Size) : default;

        public override void Render(DrawingContext ctx)
        {
            for (int i = 0; i < _at.Length; i++)
            {
                var r = _at[i];
                if (r.Width <= 0 || r.Height <= 0) continue;
                var corners = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(r), new RectangleGeometry(r, LivePanelRadius, LivePanelRadius));
                ctx.DrawGeometry(LivePaint.Frame, null, corners);
                if (i == 0) ctx.DrawRectangle(null, Outline, r.Deflate(0.75), LivePanelRadius, LivePanelRadius);
            }
        }
    }
}
