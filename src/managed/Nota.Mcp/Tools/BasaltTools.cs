// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// MCP tools — Nota Basalt (instrument kind 21, specs/154): what moves what, by name, and one
// connection set at a time. Every other parameter is a raw 0..1 value by its id or index.

using System.ComponentModel;
using ModelContextProtocol.Server;
using Nota.Application;
using Nota.Application.Displays;
using Nota.Engine;
using Nota.Mcp.Devices;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class BasaltTools(TrackCollection tracks, EditHistory history, IEngineDispatch dispatch, IArrangementRefresh refresh)
    : ToolGroup(dispatch, refresh, history.BeginGroup, history.EndGroup)
{
    private const int Kind = 21, ScopeSize = 66, ScopeSources = 4;

    public sealed record BasaltRouteRow(int Slot, string Source, string Target, double DepthPercent, double SourceNow);
    public sealed record BasaltMacroRow(int Macro, string Name, double Percent);
    public sealed record BasaltReading(string Summary, int ActiveVoices, string[] Oscillators, string[] Filters, string[] Movers, string[] Effects,
        BasaltRouteRow[] Routes, BasaltMacroRow[] Macros, string Guide);

    private const string Guide =
        "Raw ids, all 0..1. o1..o3: table, mode, semi (.5 = 0 st, 1/48 per semitone), pos, shape, level. xinto xbend xring xmove xpitch; noise colour feedback. "
        + "f1 f2: type, cut, reso, drive; in2 (0 series, 1 side by side), out (0 filter 1, 1 filter 2). e1..e4: a d s r loop (e1 is the volume). "
        + "m1..m4: kind (0 LFO, .5 steps, 1 phrase), rate, blend, glide, s1..s16 steps, p1..p16 phrase shapes (n/6). k1..k8 macros. i1 i2: type amt tone; "
        + "s1 s2: type amt size; eqlow eqmid eqhigh; unison detune glide mono volume. A choice is index / (count - 1). "
        + "Connections: set source, target and depthPercent.";

    private InstrumentEdit? Edit(int track) => tracks.FindById(track)?.Devices.EditInstrument() is { Kind: Kind } edit ? edit : null;

    private static Dictionary<string, int> Ids(InstrumentEdit edit) => Enumerable.Range(0, edit.Count).ToDictionary(edit.Id);

    private static IEnumerable<(int Slot, int Source, int Target, double Depth)> Routes(InstrumentEdit edit, Dictionary<string, int> at)
    {
        for (int slot = 1; slot <= BasaltRouting.Slots; slot++)
        {
            int source = BasaltRouting.SourceAt(edit.Get(at[$"r{slot}src"])), target = BasaltRouting.TargetAt(edit.Get(at[$"r{slot}dst"]));
            if (source > 0 && source < BasaltRouting.Sources && target > 0 && target < BasaltRouting.Targets.Length)
                yield return (slot, source, target, BasaltRouting.AmountAt(edit.Get(at[$"r{slot}amt"])));
        }
    }

    [ProfileRead(ProfileFamily.Instrument, Kind, "nota-basalt"), Description(
        "Read a Nota Basalt track (built-in instrument kind 21 — a wavetable synth built around modulation): the oscillators, filters, movers and "
        + "effects in words, every connection (source, target, depth in % and where the source is now, 0..1), the eight macros with their names, "
        + "and a guide to the raw ids. Null if the track isn't a Basalt.")]
    public Task<BasaltReading?> ReadBasalt(int trackId) => Read<BasaltReading?>(() =>
    {
        if (Edit(trackId) is not { } edit) return null;
        var at = Ids(edit);
        string Text(string id) => edit.Text(at[id]);
        float Get(string id) => edit.Get(at[id]);
        var scope = new float[ScopeSize];
        int read = tracks.FindById(trackId)!.ReadInstrumentScope(scope);
        double Now(int source) => read >= ScopeSize ? Math.Round(scope[ScopeSources + source], 3) : 0;
        var routes = Routes(edit, at).Select(r => new BasaltRouteRow(r.Slot, BasaltRouting.Names[r.Source], edit.Name(at[BasaltRouting.Targets[r.Target]]),
            Math.Round(r.Depth * 100, 1), Now(r.Source))).ToArray();
        var oscillators = Enumerable.Range(1, 3).Select(n => $"Osc {n}: {Text($"o{n}table")}, {Text($"o{n}semi")}, position {Text($"o{n}pos")}, {Text($"o{n}mode")} {Text($"o{n}shape")}, level {Text($"o{n}level")}").ToArray();
        var filters = Enumerable.Range(1, 2).Select(n => $"Filter {n}: {Text($"f{n}type")} at {Text($"f{n}cut")}, resonance {Text($"f{n}reso")}, drive {Text($"f{n}drive")}").ToArray();
        var movers = Enumerable.Range(1, 4).Select(n => $"Move {n}: {Text($"m{n}kind")}, {Text($"m{n}rate")}").ToArray();
        var effects = new[] { ("i1", "Insert 1"), ("i2", "Insert 2"), ("s1", "Space 1"), ("s2", "Space 2") }.Where(e => Get(e.Item1 + "type") > 0)
            .Select(e => $"{e.Item2}: {Text(e.Item1 + "type")} {Text(e.Item1 + "amt")}").ToArray();
        var macros = Enumerable.Range(1, 8).Select(n => new BasaltMacroRow(n, Text($"k{n}name"), Math.Round(Get($"k{n}") * 100, 1))).ToArray();
        int sounding = Enumerable.Range(1, 3).Count(n => Get($"o{n}level") > 0);
        string summary = $"Nota Basalt · {Text("mono")} · {sounding} of 3 oscillators · {BasaltShapes.Unison(Get("unison"))} unison · {routes.Length} of {BasaltRouting.Slots} connections";
        return new BasaltReading(summary, edit.VoiceCount, oscillators, filters, movers, effects, routes, macros, Guide);
    });

    [ProfileSet(ProfileFamily.Instrument, Kind), Description(
        "Connect a source to a control of a Nota Basalt (kind 21), one undo step. source: Env 1..4, Move 1..4, Macro 1..8, Velocity, Key, Mod wheel, "
        + "Pressure. target: a control by its name ('Filter 1 · Cutoff') or id ('f1cut'). depthPercent -100..100 (default 35); 0 removes the "
        + "connection. A pair that is already connected takes the new depth.")]
    public Task<string> SetBasalt(int trackId, string? source = null, string? target = null, double? depthPercent = null) => Mutate(() =>
    {
        if (Edit(trackId) is not { } edit) return $"error: track {trackId} is not a Nota Basalt";
        int src = string.IsNullOrWhiteSpace(source) ? 0 : Array.FindIndex(BasaltRouting.Names, n => n.Equals(source.Trim(), StringComparison.OrdinalIgnoreCase));
        if (src <= 0) return $"error: no source '{source}'";
        var at = Ids(edit);
        int dst = Enumerable.Range(1, BasaltRouting.Targets.Length - 1).FirstOrDefault(t => target is not null
            && (BasaltRouting.Targets[t].Equals(target.Trim(), StringComparison.OrdinalIgnoreCase) || edit.Name(at[BasaltRouting.Targets[t]]).Equals(target.Trim(), StringComparison.OrdinalIgnoreCase)));
        if (dst == 0) return $"error: nothing moves '{target}'";
        double depth = Math.Clamp(depthPercent ?? 35, -100, 100) / 100;
        var used = Routes(edit, at).ToArray();
        int slot = used.FirstOrDefault(r => r.Source == src && r.Target == dst).Slot;
        string name = $"{BasaltRouting.Names[src]} → {edit.Name(at[BasaltRouting.Targets[dst]])}";
        if (depth == 0 && slot == 0) return $"error: {name} is not connected";
        if (slot == 0) slot = Enumerable.Range(1, BasaltRouting.Slots).Except(used.Select(r => r.Slot)).FirstOrDefault();
        if (slot == 0) return $"error: all {BasaltRouting.Slots} connections are used";
        if (depth == 0) (src, dst) = (0, 0);
        edit.WriteParameters([(at[$"r{slot}src"], BasaltRouting.SourceValue(src)), (at[$"r{slot}dst"], BasaltRouting.TargetValue(dst)), (at[$"r{slot}amt"], BasaltRouting.AmountValue(depth))]);
        return depth == 0 ? $"{name}: removed" : $"{name} at {depth * 100:+0;-0} %";
    });
}
