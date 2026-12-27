// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Session view in the Live look (docs/LIVE-WORKSPACE.md). Same cells, selection and
// commands as Nota's own layout; what differs is where they sit and how tall they are: tracks,
// then Returns, then the Master column, which holds the scenes; low slots in the clip's solid
// colour; a status row with the stop key and the clip's progress; mixer strips with an upright
// fader. The sizes and painting of that layout live here; the grid and mixer builders ask _live.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class SessionView
{
    // A row is 18 high with its line, the columns stand 2 apart (measured off Live 13).
    private const double LiveCellH = 18, LiveHeaderH = 20, LiveColGap = 2;
    private const double LiveTrackW = 100, LiveReturnW = 100, LiveMasterW = 116;
    private const double LiveLaunchW = 18, LiveStripH = 104, LiveFaderW = 18, LiveKeyW = 26, LiveKeyH = 13;

    // The Live look, with the grid the way Live has it. Turned (Scenes across) the grid keeps Nota's
    // layout in every look: there is no Master column for the scenes to share.
    private bool _live;
    private double _gap = Gap;

    private static bool LiveLook => NotaThemeService.Look == Look.Live;

    private void OnLookChanged()
    {
        if (_live != (LiveLook && !_across)) Refresh();
    }

    private static readonly IPen LiveLine = new Pen(LivePaint.Line, 1);
    private static readonly IPen LiveSelPen = new Pen(LivePaint.Selection, 1);

    private Control _toolbar = null!;
    private Border _gridArea = null!;

    // The toolbar's row goes: launch quantum and session record are in the control bar, stop and
    // Back to Arrangement under the scenes, and the rest in the menu beside them.
    private void DressLive()
    {
        _toolbar.IsVisible = !_live;
        _gridArea.Background = _live ? LivePaint.Line : NotaPalette.BgSunken;
        _gridArea.BorderThickness = new Thickness(_live ? 0 : 1);
    }

    /// <summary>What a column or cell stands on: lighter on the selected track and scene.</summary>
    private IBrush LiveTone(Column? c, int scene = -1)
        => (c is not null && IsSelected(c)) || (scene >= 0 && _sel.Scene == scene && _sel.Kind == SelKind.Scene) ? LivePaint.Lit : NotaPalette.Panel;

    private bool IsSelected(Column c) => c.Kind is ColKind.Track or ColKind.Group
        ? _sel.Kind == SelKind.Slot && _sel.TrackId == c.TrackId
        : _sel.Kind == SelKind.Bus && _sel.TrackId == BusId(c);

    /// <summary>The ground of an empty cell: its column's tone and the line under the row.</summary>
    private void DrawLiveGround(DrawingContext ctx, Rect r, IBrush tone)
    {
        ctx.FillRectangle(tone, r);
        ctx.DrawLine(LiveLine, new Point(0, r.Height - 0.5), new Point(r.Width, r.Height - 0.5));
    }

    // ---- the room between the tracks and the Returns ----------------------------------------

    // Tracks stand at the left, Returns and the Main at the right; what is left over between
    // them takes files and devices (the grid's own drop, which starts a track).
    private readonly List<LiveFiller> _fillers = [];

    private void AddLiveFiller()
    {
        LiveFiller Fill(Panel row, bool text) { var f = new LiveFiller(text); _fillers.Add(f); row.Children.Add(f); return f; }
        Fill(_headerRow, false);
        Fill(_cellsRow, true);
        Fill(_footerRow, false);
        FitLiveFiller();
    }

    private void FitLiveFiller()
    {
        if (_fillers.Count == 0) return;
        double columns = _cols.Sum(c => c.Width) + _cols.Count * LiveColGap;
        double room = Math.Max(0, _outerScroll.Bounds.Width - columns);
        foreach (var f in _fillers) f.Width = room;
    }

    private sealed class LiveFiller : Control
    {
        private readonly bool _text;
        public LiveFiller(bool text) { _text = text; }
        public override void Render(DrawingContext ctx)
        {
            ctx.FillRectangle(NotaPalette.Panel, new Rect(Bounds.Size));
            if (!_text || Bounds.Width < 90) return;
            var ft = Ft(Loc.T("session.live.drop_here"), NotaFonts.Sans, 11, NotaPalette.TextTertiary, Bounds.Width - 16);
            ctx.DrawText(ft, new Point((Bounds.Width - ft.Width) / 2, (Bounds.Height - ft.Height) / 2));
        }
    }

    // ---- under the scenes: stop, Back to Arrangement, the view's menu --------------------------

    private Border? _liveBack;

    private Control LiveMainStatus()
    {
        var row = new DockPanel { Height = LiveCellH, LastChildFill = false };
        Border Key(Control glyph, string tip, Action<Control> press)
        {
            var key = new Border { Width = 22, Height = 14, Background = LivePaint.Box, Margin = new Thickness(2, 0, 0, 0), Cursor = new Cursor(StandardCursorType.Hand), Child = glyph };
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;
            ToolTip.SetTip(key, tip);
            Avalonia.Automation.AutomationProperties.SetName(key, tip);
            key.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(key).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                press(key);
            };
            return key;
        }
        var stop = Key(new Border { Width = 8, Height = 8, Background = NotaPalette.TextPrimary }, Loc.T("session.stop_every_session_clip"), _ => { _engine.Session.StopAll(); UpdateStates(); });
        _liveBack = Key(new Glyph(GlyphKind.Arrangement, 11), Loc.T("session.toolbar.stop_session_clips_and_hand"), _ => { _engine.Session.ReturnToArrangement(); UpdateStates(); });
        var more = Key(new Glyph(GlyphKind.CaretDown, 9), Loc.T("session.toolbar.more_session_controls"), at => LiveOptions().ShowAt(at));
        more.Margin = new Thickness(0, 0, 2, 0);
        DockPanel.SetDock(more, Dock.Right);
        row.Children.Add(more);
        row.Children.Add(stop);
        row.Children.Add(_liveBack);
        SyncLiveBack();
        return row;
    }

    // Lit while Session clips hold tracks back from the Arrangement.
    private void SyncLiveBack()
    {
        if (_liveBack is null) return;
        _liveBack.Background = _sessionActive ? LivePaint.Hot : LivePaint.Box;
        ((Glyph)_liveBack.Child!).Foreground = _sessionActive ? NotaPalette.InkOn(LivePaint.Hot) : NotaPalette.TextPrimary;
    }

    private MenuFlyout LiveOptions()
    {
        var session = _engine.Session;
        MenuItem Check(string header, bool on, Action flip)
        {
            var mi = new MenuItem { Header = header, ToggleType = MenuItemToggleType.CheckBox, IsChecked = on };
            mi.Click += (_, _) => flip();
            return mi;
        }
        MenuItem Do(string header, Action act) { var mi = new MenuItem { Header = header }; mi.Click += (_, _) => act(); return mi; }
        var length = new MenuItem { Header = Loc.T("session.toolbar.fixed_record_length_in_bars") };
        foreach (int bars in FixedBars)
        {
            var mi = new MenuItem { Header = bars == 0 ? Loc.T("common.off") : bars.ToString(NotaNum.Culture), ToggleType = MenuItemToggleType.Radio, IsChecked = Math.Abs(bars * 4 - session.RecordLengthBeats) < 1e-6 };
            mi.Click += (_, _) => { session.RecordLengthBeats = bars * 4.0; SyncToolbar(); RebuildInspector(); };
            length.Items.Add(mi);
        }
        var menu = new MenuFlyout();
        foreach (var item in new Control[]
        {
            Check(Loc.T("session.live.device_slots"), _showDevices, () => { _showDevices = !_showDevices; Refresh(); }),
            Check("I/O", _showIO, () => { _showIO = !_showIO; Refresh(); }),
            Check(Loc.T("common.sends"), _showSends, () => { _showSends = !_showSends; Refresh(); }),
            Check(Loc.T("common.mixer"), _showMixer, () => { _showMixer = !_showMixer; Refresh(); }),
            Check(Loc.T("session.toolbar.inspector"), InspectorOpen, () => SetInspectorOpen(!InspectorOpen)),
            new Separator(),
            Do(Loc.T("session.toolbar.capture_scene"), CaptureScene),
            Do(Loc.T("session.grid.scene"), AppendScene),
            length,
            Check(Loc.T("session.toolbar.follow"), session.FollowEnabled, () => { session.FollowEnabled = !session.FollowEnabled; SyncToolbar(); RebuildInspector(); }),
            Do(Loc.T("session.toolbar.turn_to_across"), () => SetAcross(true)),
        }) menu.Items.Add(item);
        return menu;
    }

    private void AppendScene()
    {
        int s = _engine.Session.InsertScene(_engine.Session.SceneCount);
        Refresh();
        if (s >= 0) Select(new Selection(SelKind.Scene, 0, s));
    }

    // ---- device slots --------------------------------------------------------------------------

    private bool _showDevices = true;
    private const int MostDeviceRows = 6;

    /// <summary>The rows every strip gives its devices: the longest chain, and one free.</summary>
    private int DeviceRows()
    {
        int most = 0;
        for (int i = 0; i < _tracks.Count; i++)
            if (_tracks.TryGetSnapshot(i, out var t) && _tracks.FindById(t.Id) is { } track) most = Math.Max(most, DeviceCount(track));
        return Math.Clamp(most + 1, 3, MostDeviceRows);
    }

    private static int DeviceCount(Track track)
        => track.Devices.MidiEffectCount + (track.Devices.HasInstrument ? 1 : 0) + track.Devices.AudioEffectCount;

    /// <summary>A track's devices in the mixer: the dot switches one on and off, the name opens the
    /// chain. Reads the chain again a few times a second, so a device added elsewhere shows.</summary>
    private sealed class DeviceSlots : StackPanel
    {
        private readonly SessionView _o;
        private readonly Column _c;
        private readonly int _rows;
        private string _shown = "?";
        private int _tick;

        public DeviceSlots(SessionView o, Column c, int rows)
        {
            _o = o; _c = c; _rows = rows;
            Height = rows * LiveCellH;
            Background = Brushes.Transparent;
            ClipToBounds = true;
            if (c.Kind != ColKind.Master)
            {
                DragDrop.SetAllowDrop(this, true);
                DragDrop.AddDragOverHandler(this, (_, e) => { e.DragEffects = o.DragEffectFor(e, c, header: true); e.Handled = true; });
                DragDrop.AddDropHandler(this, (_, e) =>
                {
                    if (o.TryDeviceDrop(e, c)) return;
                    var items = BrowserView.DroppedItems(e);
                    if (items.Count > 0) { o.RaiseDrop(items[0], c.TrackId, -1, c.IsInstrument); e.Handled = true; }
                });
            }
            Read();
        }

        public void Tick() { if (++_tick % 12 == 0) Read(); }

        private readonly record struct Slot(string Name, bool Off, Action<bool>? SetOff);

        private List<Slot> Chain()
        {
            var list = new List<Slot>();
            var track = _c.Kind == ColKind.Master ? _o._engine.MasterTrack : _o._engine.Tracks.FindById(_c.TrackId);
            if (track is not { IsAvailable: true }) return list;
            var d = track.Devices;
            for (int i = 0; i < d.MidiEffectCount; i++) { int at = i; list.Add(new(d.GetMidiEffectName(at), d.IsMidiEffectBypassed(at), off => d.SetMidiEffectBypassed(at, off))); }
            if (d.HasInstrument) list.Add(new(d.GetAudioEffectName(-1), d.IsAudioEffectBypassed(-1), off => d.SetAudioEffectBypassed(-1, off)));
            for (int i = 0; i < d.AudioEffectCount; i++) { int at = i; list.Add(new(d.GetAudioEffectName(at), d.IsAudioEffectBypassed(at), off => d.SetAudioEffectBypassed(at, off))); }
            return list;
        }

        private void Read()
        {
            var chain = Chain();
            string now = string.Join('\n', chain.Select(s => s.Name + (s.Off ? "-" : "+")));
            if (now == _shown) return;
            _shown = now;
            Children.Clear();
            for (int i = 0; i < Math.Min(chain.Count, _rows); i++)
            {
                bool rest = i == _rows - 1 && chain.Count > _rows;   // no room for them all: the last row counts what is left
                Children.Add(rest ? Row(new("+ " + (chain.Count - i).ToString(NotaNum.Culture), true, null)) : Row(chain[i]));
            }
        }

        private Control Row(Slot slot)
        {
            var row = new DockPanel { Height = LiveCellH - 1, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand) };
            var dot = new Avalonia.Controls.Shapes.Ellipse { Width = 8, Height = 8, Fill = slot.Off ? LivePaint.Box : NotaPalette.Accent, Stroke = LivePaint.BoxEdge, StrokeThickness = 1 };
            var hit = new Border { Width = LiveLaunchW, Background = Brushes.Transparent, Child = slot.SetOff is null ? null : dot };
            hit.PointerPressed += (_, e) =>
            {
                if (slot.SetOff is null || !e.GetCurrentPoint(hit).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                slot.SetOff(!slot.Off);
                Read();
                _o.ArrangementChanged?.Invoke();
            };
            ToolTip.SetTip(hit, slot.Off ? Loc.T("device_chain.bypassed_click_to_enable") : Loc.T("device_chain.active_click_to_bypass"));
            var name = new TextBlock
            {
                Text = slot.Name.StartsWith("Nota ", StringComparison.Ordinal) ? slot.Name[5..] : slot.Name, FontSize = 10.5,
                Foreground = slot.Off ? NotaPalette.TextTertiary : NotaPalette.TextPrimary, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            };
            row.Children.Add(hit);
            row.Children.Add(name);
            row.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                bool bus = _c.Kind is ColKind.Return or ColKind.Master;
                int id = bus ? _o.BusId(_c) : _c.TrackId;
                _o.Select(new Selection(bus ? SelKind.Bus : SelKind.Slot, id, _o._sel.Scene));
                _o.TrackDevicesRequested?.Invoke(id);
            };
            return new Border { Height = LiveCellH, BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = LivePaint.Line, Child = row };
        }
    }

    /// <summary>The scenes, in the Master's column.</summary>
    private void AddLiveScenes(Panel cells)
    {
        for (int s = 0; s < _sceneCount; s++)
        {
            var cell = new SceneCell(this, s);
            _sceneCells.Add(cell);
            cells.Children.Add(cell);
        }
    }

    // ---- painting --------------------------------------------------------------------------

    /// <summary>A clip's slot: its colour, full, with the launch key at the left. While it plays or
    /// waits the key darkens, so the green or blinking triangle reads on any clip colour.</summary>
    private void DrawLiveClip(DrawingContext ctx, Rect r, SolidColorBrush color, string name, bool playing, bool queued, bool leaving, bool hover, bool held)
    {
        var ink = NotaPalette.InkOn(color);
        ctx.FillRectangle(LivePaint.Line, r);
        ctx.FillRectangle(color, new Rect(0, 0, r.Width, r.Height - 1));
        var key = new Rect(1, 1, LiveLaunchW - 2, r.Height - 3);
        if (playing || queued) ctx.DrawRectangle(LivePaint.PlayingKey, null, key, 2, 2);
        else if (hover) ctx.DrawRectangle(NotaPalette.Wash(ink, 0x30), null, key, 2, 2);
        IBrush tri = queued ? (_blinkOn ? LivePaint.Playing : NotaPalette.Wash(LivePaint.Playing, 0x40))
            : leaving && !_blinkOn ? NotaPalette.Wash(LivePaint.Playing, 0x40)
            : playing ? LivePaint.Playing : ink;
        DrawTriangle(ctx, key.Center, 7, 9, tri);
        double right = r.Width - 4;
        if (held)
        {
            right -= 10;
            Glyph.Draw(ctx, GlyphKind.Bypass, new Rect(right, (r.Height - 11) / 2, 10, 10), ink);
            right -= 3;
        }
        var text = Ft(name, NotaFonts.Sans, 10.5, ink, right - LiveLaunchW - 2);
        ctx.DrawText(text, new Point(LiveLaunchW + 2, (r.Height - 1 - text.Height) / 2));
    }

    // The slots nearly touch in this layout, so the outline goes inside the cell.
    private void DrawSelection(DrawingContext ctx, Rect r)
    {
        if (_live) ctx.DrawRectangle(null, LiveSelPen, new Rect(0.5, 0.5, r.Width - 1, r.Height - 2));
        else ctx.DrawRectangle(null, SelPen, new Rect(r.X - 1.5, r.Y - 1.5, r.Width + 3, r.Height + 3).Normalize(), NotaRadius.GroupValue - 1, NotaRadius.GroupValue - 1);
    }

    /// <summary>The row under a track's slots: its stop key, and while a clip plays the disc of how
    /// far it is and its length in beats.</summary>
    private sealed class TrackStatus : Control
    {
        private readonly SessionView _o;
        private readonly Column _c;
        private double _frac = -1, _length;
        private bool _hover;

        public TrackStatus(SessionView o, Column c)
        {
            _o = o; _c = c;
            Height = LiveCellH;
            Cursor = new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(this, c.Kind == ColKind.Group ? Loc.T("session.grid.stop_every_track_in_this") : Loc.T("session.live.track_status"));
        }

        public void Tick()
        {
            double frac = -1, length = 0;
            if (_c.Kind == ColKind.Track && _o._engine.Tracks.FindById(_c.TrackId) is { } track
                && _o._engine.Session.GetPlayingSlot(track) is int scene and >= 0)
            {
                length = _o._engine.Session.GetSlotLength(track, scene);
                frac = length > 0 ? Math.Clamp(_o._engine.Session.GetSlotPosition(track) / length, 0, 1) : 0;
            }
            if (Math.Abs(frac - _frac) < 0.004 && length == _length) return;
            _frac = frac; _length = length;
            InvalidateVisual();
        }

        protected override void OnPointerEntered(PointerEventArgs e) { _hover = true; InvalidateVisual(); }
        protected override void OnPointerExited(PointerEventArgs e) { _hover = false; InvalidateVisual(); }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            _o.StopColumn(_c);
            _o.UpdateStates();
        }

        public override void Render(DrawingContext ctx)
        {
            var r = new Rect(Bounds.Size);
            ctx.FillRectangle(_o.LiveTone(_c), r);
            var box = new Rect(3, 2, r.Width - 6, r.Height - 4);
            ctx.FillRectangle(LivePaint.Box, box);
            ctx.FillRectangle(_hover ? NotaPalette.TextPrimary : LivePaint.Mark, new Rect(LiveLaunchW / 2 - 3.5, r.Height / 2 - 3.5, 7, 7));
            if (_frac < 0) return;
            DrawPie(ctx, new Point(LiveLaunchW + 9, r.Height / 2), 5, _frac);
            var text = Ft(FormatLength(_length), NotaFonts.Sans, 10, NotaPalette.TextPrimary, r.Width - LiveLaunchW - 24);
            ctx.DrawText(text, new Point(LiveLaunchW + 18, (r.Height - text.Height) / 2));
        }
    }

    // ---- the mixer strip -----------------------------------------------------------------

    /// <summary>Gain, pan and the track keys beside the fader's triangle, the meter and its scale.</summary>
    private static Control LiveStrip(Control pan, Control gain, Panel keys, Control fader, Control meter)
    {
        var left = new StackPanel { Spacing = 3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        foreach (var part in new[] { gain, pan, keys })
        {
            part.HorizontalAlignment = HorizontalAlignment.Center;
            left.Children.Add(part);
        }
        fader.Width = LiveFaderW;
        meter.Width = MeterScale.LiveWidth;
        fader.VerticalAlignment = meter.VerticalAlignment = VerticalAlignment.Stretch;
        fader.Margin = meter.Margin = default;
        var scale = new LiveScale();
        var strip = new Grid { Height = LiveStripH, Margin = new Thickness(2, 5, 0, 5), ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto") };
        Grid.SetColumn(fader, 1);
        Grid.SetColumn(meter, 2);
        Grid.SetColumn(scale, 3);
        strip.Children.Add(left);
        strip.Children.Add(fader);
        strip.Children.Add(meter);
        strip.Children.Add(scale);
        return strip;
    }

    /// <summary>The Track Activator: the track's number, lit while the track sounds — mute, the
    /// other way round.</summary>
    private static Control Activator(string number, bool muted, Action<bool> setMute, out Action<bool> sync)
    {
        bool mute = muted;
        var text = new TextBlock { Text = number, FontSize = 11, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var key = new Border { Width = LiveKeyW, Height = 22, BorderThickness = new Thickness(1), BorderBrush = LivePaint.BoxEdge, Cursor = new Cursor(StandardCursorType.Hand), Child = text };
        void Paint()
        {
            key.Background = mute ? LivePaint.Box : NotaPalette.Accent;
            text.Foreground = mute ? NotaPalette.TextSecondary : NotaPalette.InkOn(NotaPalette.Accent);
        }
        ToolTip.SetTip(key, Loc.T("session.live.activator"));
        key.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(key).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            mute = !mute; setMute(mute); Paint();
        };
        sync = m => { if (m == mute) return; mute = m; Paint(); };
        Paint();
        return key;
    }

    // A send as Live 13 writes it: the Return's letter and name in the box, the amount while it is turned.
    private static MiniFader LiveSend(double value, string name, Func<double, string> amount)
    {
        MiniFader? send = null;
        send = new MiniFader(value, 1.0) { Default = 0, MinWidth = 0, Text = v => send is { Dragging: true } ? amount(v) : name };
        return send;
    }

    private static string SendName(int bus, string name)
    {
        char letter = (char)('A' + bus);
        return name.Length > 1 && name[0] == letter && !char.IsLetterOrDigit(name[1]) ? name : letter + "-" + name;
    }

    // What the activator reads. A track: the place F1–F8 count from — tracks and groups in the
    // project's order, folded ones included. A Return: its letter.
    private string TrackNumber(int trackId)
    {
        for (int i = 0, tracks = 0, returns = 0; i < _tracks.Count; i++)
        {
            if (!_tracks.TryGetSnapshot(i, out var t)) continue;
            bool isReturn = t.Kind == TrackKind.Return;
            if (t.Id == trackId)
                return isReturn ? ((char)('A' + returns)).ToString() : (tracks + 1).ToString(System.Globalization.CultureInfo.CurrentCulture);
            if (isReturn) returns++; else tracks++;
        }
        return "";
    }

    // ---- the Master stays in sight ---------------------------------------------------------

    // The Master's header, scenes and strip: always at the right edge, the tracks scroll under
    // them, so the scenes can be launched however many tracks there are.
    private Control[] _pinned = [];

    private void PinScenes(params Control[] parts)
    {
        _pinned = parts;
        foreach (var p in parts) p.ZIndex = 1;
        PlacePinned();
    }

    private void PlacePinned()
    {
        double behind = _outerScroll.Extent.Width - _outerScroll.Viewport.Width - _outerScroll.Offset.X;
        double shift = -Math.Max(0, behind);   // flush with the edge while tracks run on behind it
        foreach (var p in _pinned)
            if (p.RenderTransform is TranslateTransform t) t.X = shift;
            else p.RenderTransform = new TranslateTransform(shift, 0);
    }

    /// <summary>The pinned Master covers <paramref name="p"/> (in this view's coordinates).</summary>
    private bool UnderScenes(Visual from, Point p) =>
        _pinned.Length > 0 && from.TranslatePoint(p, _pinned[0]) is { X: >= 0 };
}
