// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The browser in the Live look (docs/LIVE-WORKSPACE.md): the search runs across the top, the
// places stand as a labelled list at the left, rows are low with an icon for what they are, and
// the filters sit under the list. The same parts as in the other looks, placed differently.

using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation;

namespace Nota.App;

public sealed partial class BrowserView
{
    private const double LiveRailW = 112;

    private readonly List<Control> _liveRailText = [];   // the labels and headings only this look shows
    private readonly List<Control> _iconRailOnly = [];   // the group lines of the icon rail
    private Grid _headerRow = null!;
    private StackPanel _topStack = null!;
    private DockPanel _rail = null!;
    private StackPanel _liveFilters = null!;
    private bool _live;

    private static TextBlock LiveHeading(string text)
        => new() { Text = text, FontSize = 10.5, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(8, 9, 0, 2), IsVisible = false };

    private void WatchLook()
    {
        void Changed() => DressLive();
        AttachedToVisualTree += (_, _) => { NotaThemeService.Changed -= Changed; NotaThemeService.Changed += Changed; DressLive(); };
        DetachedFromVisualTree += (_, _) => NotaThemeService.Changed -= Changed;
    }

    private void DressLive()
    {
        bool live = NotaThemeService.Look == Look.Live;
        if (live == _live) return;
        _live = live;

        // The search over the whole browser, or over the list alone.
        ((Panel)_headerRow.Parent!).Children.Remove(_headerRow);
        if (live) { Grid.SetColumnSpan(_headerRow, 2); _rootGrid.Children.Add(_headerRow); }
        else { Grid.SetColumnSpan(_headerRow, 1); _topStack.Children.Insert(0, _headerRow); }
        _headerRow.Margin = live ? new Thickness(4, 4, 4, 4) : new Thickness(8, 8, 8, 6);
        _searchWrap.Height = live ? 20 : NotaSize.Search;
        _optionsBtn.Height = live ? 20 : NotaSize.Icon;
        Grid.SetRow(_railDivider, live ? 1 : 0);
        Grid.SetRow(_body, live ? 1 : 0);
        Grid.SetRowSpan(_railDivider, live ? 1 : 2);
        Grid.SetRowSpan(_body, live ? 1 : 2);
        if (live) _railDivider.Background = NotaPalette.Panel; else _railDivider.BindResource(Border.BackgroundProperty, "Brush.SurfaceDeep");

        // The filters under the list, or over it.
        foreach (var host in new[] { _categoryChipsHost, _chipsHost })
        {
            ((Panel)host.Parent!).Children.Remove(host);
            host.Margin = live ? new Thickness(6, 3) : new Thickness(8, 0, 8, 8);
        }
        if (live) _liveFilters.Children.AddRange([_categoryChipsHost, _chipsHost]);
        else _topStack.Children.InsertRange(_topStack.Children.IndexOf(_sampleChipsHost), [_categoryChipsHost, _chipsHost]);
        _categoryChips.ItemSpacing = _categoryChips.LineSpacing = live ? 3 : 6;
        _statusBar.Height = live ? 18 : 30;

        FitRail();
        if (_vm is not null) { RebuildChips(); RebuildCategoryChips(); }
        // The rows are built at the look's height: build them again.
        foreach (var page in _pages)
        {
            var items = page.ItemsSource;
            page.ItemsSource = null;
            page.ItemsSource = items;
        }
    }

    // Folded, the list of places is its icons in every look.
    private void FitRail()
    {
        bool named = _live && !_collapsed;
        _rail.Width = named ? LiveRailW : 40;
        _collapseBtn.IsVisible = !named;   // the control bar's key shows and hides the browser
        _headerRow.IsVisible = !_live || !_collapsed;
        foreach (var t in _liveRailText) t.IsVisible = named;
        foreach (var tab in _iconRailOnly) ((Border)tab).BorderThickness = new Thickness(0, _live ? 0 : 1, 0, 0);
        foreach (var tab in _tabs)
            ((Grid)tab.Child!).Children[0].HorizontalAlignment = named ? HorizontalAlignment.Left : HorizontalAlignment.Center;
    }

    // The Live look: a row that loads by double-click says so in its menu too.
    private MenuFlyout? WithLoadItem(BrowserItem item, MenuFlyout? menu)
    {
        bool loads = item.Kind is BrowserItemKind.BuiltinInstrument or BrowserItemKind.PluginInstrument or BrowserItemKind.BuiltinEffect or BrowserItemKind.PluginEffect
            or BrowserItemKind.BuiltinMidiEffect or BrowserItemKind.Sample or BrowserItemKind.MidiFile or BrowserItemKind.Preset;
        if (!_live || !loads) return menu;
        menu ??= new MenuFlyout();
        menu.Items.Insert(0, MenuKit.Item(Loc.T("live_menu.load"), GlyphKind.Plus, () => { DismissPreview(); ItemActivated?.Invoke(item, Avalonia.Input.KeyModifiers.None); }));
        if (menu.Items.Count > 1) menu.Items.Insert(1, new Separator());
        return menu;
    }
}
