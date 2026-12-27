// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The control bar in the Live look (docs/LIVE-WORKSPACE.md), left to right as Live lays it out:
// browser · tap, tempo, signature, metronome, launch quantum · key — follow, position, play,
// stop, record · automation, session record · loop — pencil, computer keyboard, MIDI, load ·
// Session / Arrangement. The controls are the same ones the other looks show, moved between the
// bar's groups, so bindings, tooltips and the narrow-bar fit (MainWindow.TransportFit.cs) are
// shared; three keys only this bar has are made here. What it leaves out is in the ⋯ menu.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Editing.EditTools;
using Nota.Application.Localization;
using Nota.Presentation;

namespace Nota.App;

public partial class MainWindow
{
    private const double LiveBarH = 35;

    private bool _liveTransport;
    private Dictionary<Panel, Control[]>? _barOwn;   // each group's children in Nota's own order

    private ToggleButton? _liveBrowserKey, _livePencilKey;
    private Button? _liveQuantum, _liveSessionRecord;
    private TextBlock? _liveQuantumText;

    // Live's bar has no place for these; the ⋯ menu lists them at every width.
    private static readonly ToolbarPart[] LiveLeavesOut =
        [ToolbarPart.Snap, ToolbarPart.Grid, ToolbarPart.Mixer, ToolbarPart.Assistant, ToolbarPart.MeterTrack, ToolbarPart.Remote, ToolbarPart.Master];

    private HashSet<Control>? _leftOut;
    private bool LeftOut(Control c)
        => _liveTransport && (_leftOut ??= [.. LiveLeavesOut.SelectMany(ShedControls), GridSep, LoopSep, RemoteLabel, CpuBar, CpuSep]).Contains(c);

    private void ArrangeTransport()
    {
        bool live = NotaThemeService.Look == Look.Live;
        if (live == _liveTransport) return;
        _liveTransport = live;

        Panel[] groups = [ViewGroup, ConsoleGroup, ConsoleKeys, TempoGroup, ToolsGroup, RemotePanel];
        _barOwn ??= groups.ToDictionary(g => g, g => g.Children.ToArray());
        foreach (var g in groups) g.Children.Clear();
        if (live) LiveGroups();
        else foreach (var (group, own) in _barOwn) group.Children.AddRange(own);

        // The two star columns keep the transport keys in the middle of what the sides leave.
        TransportGrid.ColumnDefinitions = new ColumnDefinitions(live
            ? "Auto,Auto,*,Auto,*,Auto,Auto,Auto,Auto,Auto,Auto"
            : "Auto,Auto,Auto,Auto,Auto,*,Auto,Auto,Auto,Auto,Auto");
        Place(TempoGroup, live ? 0 : 2, live ? 0 : 10, live ? 1 : 10);
        Place(ConsoleGroup, live ? 3 : 1, 12, live ? 1 : 10);
        Place(ToolsGroup, live ? 1 : 3, live ? 8 : 10, live ? 1 : 2);
        Place(RemotePanel, live ? 5 : 6, live ? 12 : 8, live ? 1 : 6);
        Place(ViewGroup, live ? 9 : 0, live ? 10 : 2, live ? 1 : 10);

        SizeTransport(live);
        ApplyLiveFrame(live);
        RebuildLowerPanel();
        RequestTransportFit();
    }

    private void LiveGroups()
    {
        var own = _barOwn!;
        MakeLiveKeys();
        TempoSep.IsVisible = ToolsSep.IsVisible = false;
        TempoGroup.Children.AddRange([_liveBrowserKey!, Gap(8), TapChip, TempoCell, TimeSigCell, MetronomeBtn, _liveQuantum!, Gap(8), KeyChip, TempoSep, GridSep]);
        ConsoleKeys.Children.AddRange([PlayBtn, StopBtn, RecordBtn, LoopRecordCell]);
        ConsoleGroup.Children.AddRange([FollowBtn, PositionReadout, Gap(6), own[ConsoleGroup][0], Gap(6),
            AutomationToggle, ReenableAutoBtn, _liveSessionRecord!, Gap(6), LoopCell, LoopSep]);
        ToolsGroup.Children.AddRange([ToolsSep, SnapToggle, MixerToggle, ControllerToggle, ScriptsToggle, AssistantToggle, MeterTrackToggle]);
        RemotePanel.Children.AddRange([_livePencilKey!, TypingKeysBtn, SnapChip, MidiLearnBtn, RemoteBtn]);
        ViewGroup.Children.AddRange(own[ViewGroup]);
    }

    // The clip editors and the device cards take the look's sizes when they are built, so the
    // open ones are built again, each where it was shown.
    private void RebuildLowerPanel()
    {
        _deviceChain?.Refresh();
        if (_editorRoll is { } roll && _clipEditor is { } midi && _editorTrackId > 0)
        {
            bool shown = ClipEditorShown(midi);
            var clip = roll.ActiveClip;
            BuildClipEditor(clip.TrackId, clip.ClipIndex);
            if (shown) ShowClipPanel();
        }
        if (_audioEditor is { } audio && _audioEditorTrackId > 0)
        {
            bool shown = ClipEditorShown(audio);
            BuildAudioClipEditor(_audioEditorTrackId, _audioEditorClipIndex);
            if (shown) ShowAudioClipPanel();
        }
    }

    private static Border Gap(double w) => new() { Width = w };

    private void SizeTransport(bool live)
    {
        TransportBar.Height = live ? LiveBarH : (double)this.FindResource("Control.TransportBar")!;
        double small = live ? 11 : NotaType.Readout;
        foreach (var host in new Panel[] { BpmHost, TimeSigNumHost, TimeSigDenHost })
            foreach (var n in host.Children.OfType<DragNumber>()) { n.TextSize = small; n.TextWeight = live ? FontWeight.Normal : FontWeight.Medium; }
        TimeSigSlash.FontSize = live ? 11 : 16;
        BpmHost.Width = live ? 44 : 60;
        TimeSigNumHost.Width = TimeSigDenHost.Width = live ? 14 : 20;
        PositionText.MinWidth = live ? 50 : 62;
        KeyLabel.MinWidth = live ? 18 : 24;
        SnapLabel.MinWidth = live ? 26 : 36;
        foreach (var c in new Control[] { BpmUnit, PositionUnit, KeyCaption, SnapCaption, TapDots, CpuSep, ModularBtn, ToolsSep, TempoSep })
            c.IsVisible = !live;
        // Session's bars before Arrangement's lines, as Live's selectors stand.
        if (SessionBtn.Parent is StackPanel views) views.Children.Move(views.Children.IndexOf(SessionBtn), live ? 0 : 1);
        CpuBar.IsVisible = !live;
        CpuMeter.Margin = new Thickness(live ? 8 : 0, 0, 0, 0);
    }

    private static void Place(StackPanel group, int column, double left, double spacing)
    {
        Grid.SetColumn(group, column);
        group.Margin = new Thickness(left, 0, 0, 0);
        group.Spacing = spacing;
        group.VerticalAlignment = VerticalAlignment.Center;
    }

    private void MakeLiveKeys()
    {
        if (_liveBrowserKey is not null) return;
        ToggleButton Key(GlyphKind glyph, string name, Action press)
        {
            var key = new ToggleButton { Classes = { "tp-icon" }, Content = new Glyph(glyph, 14) };
            Avalonia.Automation.AutomationProperties.SetName(key, name);
            ToolTip.SetTip(key, name);
            key.Click += (_, _) => { press(); SyncLiveKeys(); };
            return key;
        }
        _liveBrowserKey = Key(GlyphKind.Sidebar, Loc.T("commands.toggle_browser"), () => _commands.Run("view.toggleBrowser"));
        _livePencilKey = Key(GlyphKind.Pencil, Loc.T("commands.draw_mode"), () => _commands.Run("edit.drawMode"));

        _liveSessionRecord = new Button { Classes = { "tp-icon" }, Content = new Glyph(GlyphKind.RecordRing, 12) };
        Avalonia.Automation.AutomationProperties.SetName(_liveSessionRecord, Loc.T("session.toolbar.session_rec"));
        ToolTip.SetTip(_liveSessionRecord, Loc.T("session.toolbar.record_into_the_armed_track"));
        _liveSessionRecord.Click += (_, _) => _session?.SessionRec();

        _liveQuantumText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        _liveQuantum = new Button
        {
            Classes = { "pill" },
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 5,
                Children = { _liveQuantumText, new Glyph(GlyphKind.CaretDown, 9) { VerticalAlignment = VerticalAlignment.Center } },
            },
        };
        ToolTip.SetTip(_liveQuantum, Loc.T("session.toolbar.launch_quantize_when_clips_and"));
        _liveQuantum.Click += (_, _) =>
        {
            var menu = SessionView.QuantumMenu(Engine.Session, () => { SyncLiveKeys(); _session?.SyncToolbar(); });
            menu.ShowAt(_liveQuantum);
        };

        Browser.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) SyncLiveKeys(); };
        ClipToolPrefs.Changed += SyncLiveKeys;
        Closed += (_, _) => ClipToolPrefs.Changed -= SyncLiveKeys;
        // The quantum also changes with a project, a script or the Session's own menu.
        var follow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        follow.Tick += (_, _) => { if (_liveTransport) SyncLiveKeys(); };
        Opened += (_, _) => follow.Start();
        Closed += (_, _) => follow.Stop();
        if (IsVisible) follow.Start();
        SyncLiveKeys();
    }

    private void SyncLiveKeys()
    {
        if (_liveBrowserKey is null || _vm is null) return;
        _liveBrowserKey.IsChecked = Browser.IsVisible;
        _livePencilKey!.IsChecked = ClipToolPrefs.State.Primary == EditTool.Draw;
        _liveQuantumText!.Text = SessionView.QuantumLabel(Engine.Session);
    }
}
