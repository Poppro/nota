// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Basalt's parameters as its card reads and edits them (specs/154), by id, with the 32 routes on
// top: what moves a knob and how far, added and removed as one undo step each.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application.Displays;
using Nota.Application.Localization;

namespace Nota.App;

internal readonly record struct BasaltRoute(int Slot, int Source, int Target, double Amount);

internal sealed class BasaltPatch
{
    private readonly InstrumentCardEditing _edit;
    private readonly Dictionary<string, int> _index = [];
    private readonly int _firstRoute;

    public BasaltPatch(InstrumentCardEditing edit)
    {
        _edit = edit;
        for (int i = 0; i < edit.Count; i++) _index[edit.Id(i)] = i;
        _firstRoute = Index("r1src");
    }

    public InstrumentCardEditing Edit => _edit;
    public int Index(string id) => _index.GetValueOrDefault(id, -1);
    public float Get(string id) => Index(id) is var i and >= 0 ? _edit.Get(i) : 0f;
    public int Pick(string id, int count) => Math.Clamp((int)Math.Round(Get(id) * (count - 1)), 0, count - 1);
    public void Set(string id, double value) { if (Index(id) is var i and >= 0) _edit.Set(i, (float)Math.Clamp(value, 0, 1)); }
    public void Begin(string id) { if (Index(id) >= 0) _edit.Begin(id); }
    public void End(string id) { if (Index(id) >= 0) _edit.End(id); }
    /// <summary>A click: one gesture.</summary>
    public void Once(string id, double value) { Begin(id); Set(id, value); End(id); }
    public float Default(string id) => Index(id) is var i and >= 0 ? _edit.Default(i) : 0f;
    public string Name(string id) => Index(id) is var i and >= 0 ? _edit.Name(i) : id;

    // ---- routes --------------------------------------------------------------------------

    /// <summary>The connected routes, in the order of their slots.</summary>
    public IReadOnlyList<BasaltRoute> Routes { get; private set; } = [];

    /// <summary>Counts the changes of <see cref="Routes"/>, whoever read them.</summary>
    public int RoutesVersion { get; private set; } = 1;

    public void ReadRoutes()
    {
        var found = new List<BasaltRoute>();
        for (int slot = 0; slot < BasaltRouting.Slots && _firstRoute >= 0; slot++)
        {
            int at = _firstRoute + slot * 3, source = BasaltRouting.SourceAt(_edit.Get(at));
            if (source is <= 0 or >= BasaltRouting.Sources) continue;
            int target = BasaltRouting.TargetAt(_edit.Get(at + 1));
            if (target > 0 && target < BasaltRouting.Targets.Length) found.Add(new(slot, source, target, BasaltRouting.AmountAt(_edit.Get(at + 2))));
        }
        if (found.SequenceEqual(Routes)) return;
        Routes = found;
        RoutesVersion++;
    }

    public IEnumerable<BasaltRoute> To(int target) => Routes.Where(r => r.Target == target);
    public int From(int source) => Routes.Count(r => r.Source == source);

    /// <summary>Connects a source; one that is already there takes the new depth. False when all 32 are used.</summary>
    public bool Add(int source, int target, double amount)
    {
        ReadRoutes();
        var same = Routes.Where(r => r.Source == source && r.Target == target).ToArray();
        int slot = same.Length > 0 ? same[0].Slot
            : Enumerable.Range(0, BasaltRouting.Slots).Except(Routes.Select(r => r.Slot)).DefaultIfEmpty(-1).First();
        if (slot < 0) return false;
        Write(slot, source, target, amount);
        return true;
    }

    public void Remove(int slot) => Write(slot, 0, 0, 0);

    private void Write(int slot, int source, int target, double amount)
    {
        int at = _firstRoute + slot * 3;
        _edit.Instrument?.WriteParameters([
            (at, BasaltRouting.SourceValue(source)), (at + 1, BasaltRouting.TargetValue(target)), (at + 2, BasaltRouting.AmountValue(amount))]);
        ReadRoutes();
    }

    public static string DepthId(int slot) => NotaNum.F($"r{slot + 1}amt");
    public static string DepthText(double amount) => NotaNum.Unit(amount * 100, "+0;−0;0", "%");

    /// <summary>What a source is called: a macro by the name it was given.</summary>
    public string SourceName(int source) => source switch
    {
        >= BasaltRouting.Env and < BasaltRouting.Move => Loc.F("device.basalt.env_number", source - BasaltRouting.Env + 1),
        >= BasaltRouting.Move and < BasaltRouting.Macro => Loc.F("device.basalt.move_number", source - BasaltRouting.Move + 1),
        >= BasaltRouting.Macro and < BasaltRouting.Velocity => MacroName(source - BasaltRouting.Macro),
        BasaltRouting.Velocity => Loc.T("device.basalt.velocity"),
        BasaltRouting.Key => Loc.T("device.basalt.key"),
        BasaltRouting.Wheel => Loc.T("device.basalt.mod_wheel"),
        BasaltRouting.Pressure => Loc.T("device.basalt.pressure"),
        _ => "",
    };

    // ---- macro names ---------------------------------------------------------------------

    /// <summary>The words a macro can be called, in the engine's order; the first stands for its number.</summary>
    public static readonly string[] Words =
    [
        "Macro", "Growl", "Bite", "Open", "Dirt", "Wobble", "Air", "Room", "Width", "Bright", "Snap", "Space", "Shine", "Body", "Echo", "Soft",
        "Step", "Peak", "Edge", "Drive", "Tone", "Ring", "Detune", "Vowel", "Breath", "Glow", "Low", "Chorus", "Motion", "Attack", "Decay",
        "Release", "Noise", "Punch", "Warmth", "Metal", "Blend", "Speed", "Depth", "Grain", "Weight",
    ];

    public static string MacroNameId(int macro) => NotaNum.F($"k{macro + 1}name");
    public string MacroName(int macro) => Pick(MacroNameId(macro), Words.Length) is var w and > 0 ? Words[w] : Loc.F("device.basalt.macro_number", macro + 1);
}
