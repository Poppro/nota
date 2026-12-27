// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The arrangement in the Live look (docs/LIVE-WORKSPACE.md). A track's header is four columns —
// its name on its own colour with a round fold key, its routing, its mixer, its meter — in rows
// of 17 px, of which a low track shows as many as fit; Returns and the Main are built the same
// way. The controls are wired as on Nota's own cards (BuildTrackCard, BuildSlimRow) and kept in
// the same lists, so meters, automation, selection and undo need not know the difference.
// Around them: a thin overview, a time ruler with the H and W keys at the bottom, and sections
// set and stepped through from the top right corner.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class ArrangementView
{
    private const double LiveBoxH = 15, LiveRowGap = 2;
    private const double LiveIoW = 70, LiveMixW = 88, LiveMeterW = 12;
    private const double LiveOverviewH = 14, LiveTimeH = 20;

    private bool LiveHeaders => _headerLook == Look.Live;

    // Track id → its number, as the Session counts them; made once per rebuild.
    private readonly Dictionary<int, int> _liveNumbers = new();

    private void NumberLiveTracks()
    {
        _liveNumbers.Clear();
        foreach (int id in AllTrackRowIds()) _liveNumbers[id] = _liveNumbers.Count + 1;
    }

    // ---- a track -------------------------------------------------------------------------------

    private Control BuildLiveCard(TrackVM t)
    {
        double rowH = HeaderRowHeight(t);
        _cardTiers[t.Id] = TierFor(rowH);
        var track = _engine?.Tracks.FindById(t.Id);
        var ink = NotaPalette.InkOn(TrackBrush(t.ColorIndex));

        // Name: the fold key, the name, and under it whatever this track carries besides.
        var titleName = HeaderName(t, out var name);
        name.Foreground = ink;
        name.FontSize = 11;
        name.FontWeight = FontWeight.Medium;
        var extras = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 2, LineSpacing = 2, Margin = new Thickness(3, 0, 0, 0) };
        if (t.Player is { } player) extras.Children.Add(PlayerTag(player));
        if (!t.IsGroup && TakesToggle(t) is { } takes) extras.Children.Add(takes);
        if (t.IsGroup) extras.Children.Add(LinkToggle(t));
        else if (LinkMemberMark(t) is { } mark) extras.Children.Add(mark);
        if (ArrangementCue(t) is { } cue) extras.Children.Add(cue);
        var keys = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        AutomationHeaderKey.Insert(keys.Children, t.Id, _engine?.Tracks, AutoShown, HeaderKey);   // show / hide its lane (specs/138)
        if (keys.Children.Count > 0) extras.Children.Add(keys);
        bool folded = t.IsGroup ? _fold.IsFolded(t.Id) : TrackIsLow(t.Id);
        var block = LiveNameBlock(TrackBrush(t.ColorIndex), ink, folded, () => { if (t.IsGroup) ToggleCollapse(t.Id); else FoldRow(t.Id); },
            t.IsGroup ? NameWithCount(titleName, SliceOf(t)) : titleName, extras);
        if (t.Frozen || t.LiveRole != 0)
        {
            var badge = new Glyph(t.LiveRole == 1 ? GlyphKind.ChainLink : GlyphKind.Freeze, 10) { Foreground = ink, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 4, 0) };
            block.Children.Add(badge);
        }

        // Routing: from, monitor, to.
        var io = LiveColumn();
        bool audio = !t.IsInstrument && !t.IsReturn && !t.IsGroup;
        if (audio)
        {
            var monitor = LiveMonitor(t.Id);
            io.Children.Add(BuildInputCombo(t.Id, monitor));
            io.Children.Add(monitor.Chip);
        }
        else if (t.IsInstrument) io.Children.Add(BuildMidiSourceCombo(t.Id));
        io.Children.Add(LiveText(OutputName(t.Id), Loc.T("session.mixer.output_group_a_track_to")));

        // Mixer: the activator, solo and arm; volume and pan; a box for each send.
        var first = LiveRow();
        first.Children.Add(LiveActivator(_liveNumbers.TryGetValue(t.Id, out int n) ? n.ToString(NotaNum.Culture) : "", t.Muted,
            v => ArrangementTrackMix.Apply(_engine?.Tracks, t, mute: true, v, RebuildHeaders)));
        AddCell(first, ChipToggle("S", t.Soloed, NotaPalette.Solo, v => ArrangementTrackMix.Apply(_engine?.Tracks, t, mute: false, v, RebuildHeaders)), 1);
        if (!t.IsGroup)
            AddCell(first, ArmToggle(t.Armed, (v, mods) =>
            {
                t.Armed = v;
                if (_engine is { } engine) TrackArming.Set(engine.Tracks, engine.Recorder, t.Id, v, mods);
            }), 2);
        var mix = LiveColumn();
        mix.Children.Add(first);
        var (fader, pan) = LiveVolumePan(track, t.Id, t.Volume, t.Pan);
        _volFaders[t.Id] = fader;
        _panBars[t.Id] = pan;
        mix.Children.Add(Halves(fader, pan));
        foreach (var row in LiveSends(track)) mix.Children.Add(row);

        var meter = LiveMeter();
        _meters[t.Id] = meter;
        var card = LiveCard(rowH, SliceOf(t), block, io, mix, meter);
        if (IsProcessingTrack(t.Id)) card.AttachedToVisualTree += (_, _) => Inactive.Set(card, true, interactive: true);
        var spine = new Border();
        _headerCards[t.Id] = (card, name, t.IsGroup, spine, TrackBrush(t.ColorIndex));
        PaintHeaderFill(card, t, IsTrackMultiSelected(t.Id), spine, TrackBrush(t.ColorIndex));
        AttachHeaderGestures(card, t);
        ValueEntry.SetScope(card, true);   // Tab in a value box: volume → pan on this header
        return card;
    }

    // ---- a Return, the Main ----------------------------------------------------------------------

    private Control BuildLiveFooter(int i)
    {
        bool main = i >= _returns.Count;
        var ret = main ? null : _returns[i];
        int id = ret?.Id ?? _engine?.Tracks.Master.Id ?? -1;
        var track = _engine?.Tracks.FindById(id);
        SolidColorBrush color = ret is null ? LivePaint.Main : TrackBrush(ret.ColorIndex);
        var ink = NotaPalette.InkOn(color);
        string title = ret?.Name ?? (_engine?.Tracks.Master.Name is { Length: > 0 } mn ? mn : Loc.T("session.live.main"));
        var name = new TextBlock { Text = title, FontSize = 11, FontWeight = FontWeight.Medium, Foreground = ink, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var block = LiveNameBlock(color, ink, FooterRowHeight(i) < LiveFoldBelow, () => FoldFooter(i), name, null);

        var io = LiveColumn();
        var output = LiveText(main ? MainPair() : Loc.T("session.live.main"), null);
        if (main) _liveMainOut = (TextBlock)output.Child!;
        io.Children.Add(output);

        var mix = LiveColumn();
        MiniFader fader;
        if (ret is not null)
        {
            var first = LiveRow();
            first.Children.Add(LiveActivator(SendLetter(_engine?.Tracks.GetReturnIndex(id) ?? i), ret.Muted, v => { ret.Muted = v; _engine?.Tracks.FindById(id)?.SetMute(v); }));
            AddCell(first, ChipToggle("S", ret.Soloed, NotaPalette.Solo, v => { ret.Soloed = v; _engine?.Tracks.FindById(id)?.SetSolo(v); }), 1);
            mix.Children.Add(first);
            (fader, var pan) = LiveVolumePan(track, id, ret.Volume, ret.Pan);
            _footerPans[id] = pan;
            mix.Children.Add(Halves(fader, pan));
        }
        else
        {
            // The master's level is the transport's (saved with the project), not the track's.
            fader = new MiniFader(GetMasterVolume?.Invoke() ?? 1f) { MinWidth = 0, Default = 1.0, Text = VolumeDbText };
            var undo = _engine is { } e ? new MixGesture(e.Mixer, MixGestureTarget.Master) : null;
            fader.GestureBegin += () => undo?.Begin();
            fader.GestureEnd += () => undo?.End();
            fader.ValueChanged += v => Change(undo, v, x => SetMasterVolume?.Invoke((float)x));
            ValueEntry.Attach(fader, fader.EntryField(Loc.T("common.volume"), VolumeDbText));
            mix.Children.Add(fader);
        }

        var meter = LiveMeter();
        if (ret is null) (_masterRowMeter, _masterRowFader, _masterRowDb) = (meter, fader, null);
        else { _footerMeters[id] = meter; _footerFaders[id] = fader; }

        var card = LiveCard(FooterRowHeight(i), null, block, io, mix, meter);
        bool sel = id > 0 && (id == SelTrackId || (ret is not null && _selTracks.Contains(id)));
        card.Background = sel ? LivePaint.Lit : NotaPalette.Panel;
        if (id > 0) AttachFooterGestures(card, id, ret is not null);
        return card;
    }

    // ---- folding -----------------------------------------------------------------------------

    private const double LiveFoldBelow = 30;
    private readonly Dictionary<int, double> _liveOpenHeights = new();   // what a folded row opens to again

    private bool TrackIsLow(int id) => StoredRowHeight(id) < LiveFoldBelow;

    /// <summary>Fold a track's row to its title, or open it again. A row in a multi-selection
    /// takes the selection along.</summary>
    internal void FoldRow(int id)
    {
        bool fold = !TrackIsLow(id);
        StopTrackZoom();
        foreach (int row in RowResizeTargets(id, all: false))
        {
            if (fold) _liveOpenHeights[row] = StoredRowHeight(row);
            StoreRowHeight(row, fold ? MinRowHeight : _liveOpenHeights.GetValueOrDefault(row, StandardRowHeight));
        }
        RelayoutRows();
    }

    private void FoldFooter(int i)
    {
        bool main = i >= _returns.Count;
        SetFooterHeights(main ? [] : [_returns[i].Id], main, FooterRowHeight(i) < LiveFoldBelow ? StandardRowHeight : MinRowHeight);
    }

    // ---- the parts ----------------------------------------------------------------------------

    private Border LiveCard(double height, Nota.Presentation.TraySlice? slice, Control block, Control io, Control mix, MeterBar meter)
    {
        // A member stands in from its groups' colours, one strip a level.
        var groups = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var tray in slice?.Chain ?? [])
            if (!(slice!.Heads && tray.Equals(slice.Chain[^1])))
                groups.Children.Add(new Border { Width = 5, Margin = new Thickness(0, 0, 1, 0), Background = TrackBrush(tray.ColorIndex) });
        bool wide = HeaderW >= LiveIoW + LiveMixW + LiveMeterW + 56;   // a narrow column leaves routing to the menu
        io.IsVisible = wide;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto") };
        Control Edge(Control c, double w) => new Border { Width = w, BorderThickness = new Thickness(1, 0, 0, 0), BorderBrush = LivePaint.Line, Child = c, IsVisible = c.IsVisible };
        Control[] cells = [groups, block, Edge(io, LiveIoW), Edge(mix, LiveMixW), Edge(meter, LiveMeterW)];
        for (int c = 0; c < cells.Length; c++) { Grid.SetColumn(cells[c], c); row.Children.Add(cells[c]); }
        return new Border { Width = HeaderW, Height = height, ClipToBounds = true, BorderBrush = LivePaint.Line, BorderThickness = CardBorder, Child = row };
    }

    private static Panel LiveNameBlock(IBrush color, IBrush ink, bool folded, Action fold, Control name, Control? extras)
    {
        var key = new LiveFoldKey(folded, ink) { Margin = new Thickness(3, 0, 4, 0) };
        key.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(key).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            fold();
        };
        DockPanel.SetDock(key, Dock.Left);
        name.VerticalAlignment = VerticalAlignment.Center;
        var head = new DockPanel { Height = LiveBoxH + LiveRowGap, Children = { key, name } };
        var stack = new StackPanel { Margin = new Thickness(0, 1, 2, 0), Spacing = 1, VerticalAlignment = VerticalAlignment.Top, Children = { head } };
        if (extras is not null) stack.Children.Add(extras);
        return new Panel { Background = color, Children = { stack } };
    }

    private static StackPanel LiveColumn() => new() { Spacing = LiveRowGap, Margin = new Thickness(2, 1, 2, 0), VerticalAlignment = VerticalAlignment.Top };

    private static Grid LiveRow() => new() { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 2, Height = LiveBoxH };

    private static void AddCell(Grid row, Control cell, int column) { Grid.SetColumn(cell, column); row.Children.Add(cell); }

    private static Grid Halves(Control a, Control? b)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 2, Height = LiveBoxH };
        foreach (var c in new[] { a, b })
            if (c is not null) { c.Width = double.NaN; c.MinWidth = 0; c.Height = LiveBoxH; c.VerticalAlignment = VerticalAlignment.Center; c.HorizontalAlignment = HorizontalAlignment.Stretch; }
        row.Children.Add(a);
        if (b is not null) AddCell(row, b, 1);
        return row;
    }

    private static MeterBar LiveMeter() => new() { Width = 8, MinHeight = 0, Margin = new Thickness(1, 1, 1, 1), VerticalAlignment = VerticalAlignment.Stretch };

    private static Border LiveText(string text, string? tip)
    {
        var b = new Border
        {
            Height = LiveBoxH, Background = LivePaint.Box, BorderBrush = LivePaint.BoxEdge, BorderThickness = new Thickness(1), Padding = new Thickness(4, 0),
            Child = new TextBlock { Text = text, FontSize = 10, Foreground = NotaPalette.TextSecondary, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
        };
        if (tip is not null) ToolTip.SetTip(b, tip);
        return b;
    }

    /// <summary>The Track Activator: the track's number, lit while the track is on.</summary>
    private static Border LiveActivator(string number, bool muted, Action<bool> mute)
    {
        bool off = muted;
        var text = new TextBlock { Text = number, FontSize = 10.5, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var key = new Border { Height = LiveBoxH, BorderThickness = new Thickness(1), BorderBrush = LivePaint.BoxEdge, Cursor = new Cursor(StandardCursorType.Hand), Child = text };
        ToolTip.SetTip(key, Loc.T("session.live.activator"));
        void Paint()
        {
            key.Background = off ? LivePaint.Box : NotaPalette.Accent;
            text.Foreground = off ? NotaPalette.TextSecondary : NotaPalette.InkOn(NotaPalette.Accent);
        }
        Paint();
        key.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(key).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            off = !off;
            Paint();
            mute(off);
        };
        return key;
    }

    private (MiniFader Volume, PanBar Pan) LiveVolumePan(Track? track, int id, double volume, double at)
    {
        MixGesture? Undo(MixGestureTarget target) => _engine is { } engine ? new MixGesture(engine.Mixer, target) : null;
        // One undo step a drag (specs/009), opened before the automation write and closed after it.
        var fader = new MiniFader(volume) { Default = 1.0, Text = VolumeDbText };
        var volUndo = Undo(MixGestureTarget.Volume(id));
        fader.GestureBegin += () => { volUndo?.Begin(); WriteMixerAutomation(track, AutomationTarget.Volume, begin: true); };
        fader.ValueChanged += v => Change(volUndo, v, x => { if (track is { IsAvailable: true }) track.SetVolume((float)x); });
        fader.GestureEnd += () => { WriteMixerAutomation(track, AutomationTarget.Volume, begin: false); volUndo?.End(); };
        ValueEntry.Attach(fader, fader.EntryField(Loc.T("common.volume"), VolumeDbText));

        var pan = new PanBar(at);
        var panUndo = Undo(MixGestureTarget.Pan(id));
        pan.GestureBegin += () => { panUndo?.Begin(); WriteMixerAutomation(track, AutomationTarget.Pan, begin: true); };
        pan.PanChanged += p => Change(panUndo, p, x => { if (track is { IsAvailable: true }) track.SetPan((float)x); });
        pan.GestureEnd += () => { WriteMixerAutomation(track, AutomationTarget.Pan, begin: false); panUndo?.End(); };
        ValueEntry.Attach(pan, pan.EntryField(Loc.T("common.pan")));
        return (fader, pan);
    }

    private IEnumerable<Control> LiveSends(Track? track)
    {
        if (track is null) yield break;
        var boxes = new List<Control>();
        foreach (var (bus, name) in SendBuses())
        {
            var f = new MiniFader(track.GetSend(bus), 1.0) { Default = 0, Text = VolumeDbText };
            SendControl.Attach(f, track, bus);
            ValueEntry.Attach(f, f.EntryField(Loc.F("common.send", SendLetter(bus)), VolumeDbText));
            ToolTip.SetTip(f, Loc.F("arrangement.send", SendLetter(bus), name));
            _sendFaders.Add((track, bus, f));
            boxes.Add(f);
        }
        for (int i = 0; i < boxes.Count; i += 2) yield return Halves(boxes[i], i + 1 < boxes.Count ? boxes[i + 1] : null);
    }

    // In: the input is heard; Auto: only the clips.
    private MonitorChip LiveMonitor(int trackId)
    {
        var track = _engine?.Tracks.FindById(trackId);
        bool usable = true;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 2, Height = LiveBoxH };
        var keys = new List<(Border Key, TextBlock Text, bool On)>();
        void Paint()
        {
            foreach (var (key, text, on) in keys)
            {
                bool lit = usable ? track?.Monitor == true == on : !on;
                key.Background = lit ? NotaPalette.Accent : LivePaint.Box;
                text.Foreground = lit ? NotaPalette.InkOn(NotaPalette.Accent) : usable ? NotaPalette.TextPrimary : NotaPalette.TextDisabled;
            }
            ToolTip.SetTip(row, usable ? Loc.T("session.mixer.in_hear_the_input_live") : Loc.T("arrangement.master_cant_be_monitored_it"));
        }
        foreach (var (label, on) in new[] { (Loc.T("arrangement.in"), true), (Loc.T("common.auto"), false) })
        {
            var text = new TextBlock { Text = label, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var key = new Border { BorderThickness = new Thickness(1), BorderBrush = LivePaint.BoxEdge, Cursor = new Cursor(StandardCursorType.Hand), Child = text };
            key.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(key).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                if (!usable || track is not { IsAvailable: true }) return;
                track.Monitor = on;
                Paint();
            };
            AddCell(row, key, keys.Count);
            keys.Add((key, text, on));
        }
        Paint();
        return new MonitorChip { Chip = new Border { Child = row }, SetSource = src => { usable = src != -1; Paint(); } };
    }

    // Where a track plays to: the group it is in, else the Main.
    private TextBlock? _liveMainOut;

    // The device outputs Main plays on (Preferences → Outputs), read again as they can change.
    private string MainPair()
    {
        if (_engine is not { } engine) return "";
        var setup = OutputSetupAccess.Current(engine.Audio);
        return PreferencesWindow.OutputPair(setup.MainFirst, setup.MainWidth);
    }

    private void FollowMainPair()
    {
        if (!LiveHeaders || _liveMainOut is not { } shown) return;
        string now = MainPair();
        if (shown.Text != now) shown.Text = now;
    }

    private string OutputName(int trackId)
        => _tracks.FirstOrDefault(v => v.Id == trackId) is { GroupId: > 0 } t && _tracks.FirstOrDefault(g => g.Id == t.GroupId) is { } group
            ? group.Name : Loc.T("session.live.main");

    /// <summary>The round key before a name: ▾ open, ▸ folded.</summary>
    private sealed class LiveFoldKey : Control
    {
        private readonly bool _folded;
        private readonly IBrush _ink;
        private readonly IPen _ring;

        public LiveFoldKey(bool folded, IBrush ink)
        {
            (_folded, _ink, _ring) = (folded, ink, new Pen(ink, 1.1));
            Width = 12;
            Height = LiveBoxH;
            Cursor = new Cursor(StandardCursorType.Hand);
            string tip = folded ? Loc.T("arrangement.live.open") : Loc.T("arrangement.live.fold");
            Avalonia.Automation.AutomationProperties.SetName(this, tip);
            ToolTip.SetTip(this, tip);
        }

        public override void Render(DrawingContext ctx)
        {
            ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            var c = new Point(6, Bounds.Height / 2);
            ctx.DrawEllipse(null, _ring, c, 5.2, 5.2);
            if (_folded) LiveDraw.Triangle(ctx, c + new Point(-1.5, -2.8), c + new Point(-1.5, 2.8), c + new Point(2.8, 0), _ink);
            else LiveDraw.Triangle(ctx, c + new Point(-2.8, -1.5), c + new Point(2.8, -1.5), c + new Point(0, 2.8), _ink);
        }
    }

    // ---- around the tracks ----------------------------------------------------------------------

    private RulerControl _liveTime = null!;
    private Border _liveTimeRow = null!, _scrollRow = null!;
    private Control _liveSet = null!;
    private TextBlock _overviewLabel = null!;
    private Grid _overviewGrid = null!;

    // The time under the tracks, with the keys that fit the song's height and width.
    private Border BuildLiveTimeRow()
    {
        _liveTime = new RulerControl(this, timeOnly: true) { Height = LiveTimeH };
        Border Key(string text, string tip, Action act)
        {
            var key = new Border
            {
                Width = 18, Height = LiveBoxH, Background = LivePaint.Box, Cursor = new Cursor(StandardCursorType.Hand),
                Child = new TextBlock { Text = text, FontSize = 10.5, Foreground = NotaPalette.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            ToolTip.SetTip(key, tip);
            Avalonia.Automation.AutomationProperties.SetName(key, tip);
            key.PointerPressed += (_, e) => { if (e.GetCurrentPoint(key).Properties.IsLeftButtonPressed) { e.Handled = true; act(); } };
            return key;
        }
        var header = HeaderPanel(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 3, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, LiveMeterW + 4, 0),
            Children = { Key("H", Loc.T("commands.fit_height"), FitHeight), Key("W", Loc.T("commands.fit_width"), FitWidth) },
        });
        var grid = new Grid { Height = LiveTimeH };
        grid.Children.Add(header);
        grid.Children.Add(_liveTime);
        AddSideRow(grid, header, _liveTime);
        return new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = LivePaint.Line, Child = grid, IsVisible = false };
    }

    // Set marks a section at the playhead; the arrows go from one section to the next.
    private Control BuildLiveSet()
    {
        Border Key(Control face, double w, string tip, Action act)
        {
            var key = new Border { Width = w, Height = LiveBoxH, CornerRadius = new CornerRadius(LiveBoxH / 2), Background = LivePaint.Box, Cursor = new Cursor(StandardCursorType.Hand), Child = face };
            face.HorizontalAlignment = HorizontalAlignment.Center;
            face.VerticalAlignment = VerticalAlignment.Center;
            ToolTip.SetTip(key, tip);
            Avalonia.Automation.AutomationProperties.SetName(key, tip);
            key.PointerPressed += (_, e) => { if (e.GetCurrentPoint(key).Properties.IsLeftButtonPressed) { e.Handled = true; act(); } };
            return key;
        }
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(6, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsVisible = false,
            Children =
            {
                Key(new TextBlock { Text = Loc.T("arrangement.live.set"), FontSize = 10.5, Foreground = NotaPalette.TextPrimary }, 32, Loc.T("arrangement.live.set_tip"), SetSectionHere),
                Key(new Glyph(GlyphKind.StepLeft, 8), 18, Loc.T("arrangement.live.previous"), () => StepSection(-1)),
                Key(new Glyph(GlyphKind.StepRight, 8), 18, Loc.T("arrangement.live.next"), () => StepSection(1)),
            },
        };
    }

    internal void SetSectionHere()
    {
        double at = SnapBar(PlayheadBeats);
        // Up to the next section, or eight bars; a section it falls into ends where it starts.
        double next = _sections.Where(s => s.StartBeat > at + 1e-6).Select(s => s.StartBeat).DefaultIfEmpty(at + _beatsPerBar * 8).Min();
        if (_sections.Any(s => Math.Abs(s.StartBeat - at) < 1e-6)) return;
        foreach (var s in _sections.Where(s => s.StartBeat < at && s.StartBeat + s.LengthBeats > at)) s.LengthBeats = at - s.StartBeat;
        AddSection(at, next - at);
        SectionsEdited();
        ShowSections = true;
    }

    internal void StepSection(int way)
    {
        double at = PlayheadBeats;
        var starts = _sections.Select(s => s.StartBeat).Order().ToList();
        double? to = way > 0 ? starts.Where(b => b > at + 1e-3).Cast<double?>().FirstOrDefault() : starts.Where(b => b < at - 1e-3).Cast<double?>().LastOrDefault();
        SeekTo(to ?? (way < 0 ? 0 : at));
    }

    private void DressLiveArrangement()
    {
        bool live = LiveHeaders;
        _overviewGrid.Height = live ? LiveOverviewH : OverviewH;
        _overviewLabel.IsVisible = !live;
        _zoomBar.IsVisible = !live && !_headersOnly;
        _liveSet.IsVisible = _liveTimeRow.IsVisible = live && !_headersOnly;
        _scrollRow.IsVisible = !live || _headersOnly;   // the overview and the wheel move the view
    }

    /// <summary>The grid as Live writes it over the lanes: 1/4, 1/16, 2 bars.</summary>
    private string GridText => SnapGridState.Snap.Label;

    private void RepaintRulers()
    {
        _ruler.InvalidateVisual();
        _liveTime.InvalidateVisual();
    }
}
