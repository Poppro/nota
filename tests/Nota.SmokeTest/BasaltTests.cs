// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Displays;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Mcp.Devices;
using Nota.Mcp.Tools;

namespace Nota.SmokeTest;

// Nota Basalt (specs/154): instrument kind 21 on a real track. What its card draws is held to what the
// engine plays: the waves and filters by their partials, the envelopes and movers by the live readings.
internal static class BasaltTests
{
    private const int Rate = 48000, Params = 335, ScopeSize = 66, Note = 45;

    public static IEnumerable<(bool, string)> Run()
    {
        using (var engine = new Nota.Engine.Engine())
        {
            var track = engine.Tracks.AddInstrument(InstrumentKind.Basalt);
            var edit = track.Devices.EditInstrument()!;
            var ids = Enumerable.Range(0, edit.Count).Select(edit.Id).ToArray();
            yield return (edit.Kind == 21 && edit.Count == Params && ids.Distinct().Count() == Params && edit.Name(Array.IndexOf(ids, "f1cut")) == "Filter 1 · Cutoff",
                $"Basalt makes a track with its {Params} parameters ({edit.Count})");
            if (edit.Count != Params) yield break;
            int Src = Array.IndexOf(ids, "r1src");
            yield return (Enumerable.Range(1, BasaltRouting.Sources - 1).All(s => Shows(edit, Src, BasaltRouting.SourceValue(s), BasaltRouting.Names[s]))
                && Enumerable.Range(1, BasaltRouting.Targets.Length - 1).All(t => Shows(edit, Src + 1, BasaltRouting.TargetValue(t), edit.Name(Array.IndexOf(ids, BasaltRouting.Targets[t])))),
                "The card's sources and targets are the engine's, in its order");
        }

        foreach (var r in Drawn()) yield return r;

        var catalog = new FactoryPresetCatalog();
        var presets = catalog.All().Where(p => p.Id.StartsWith("basalt/", StringComparison.Ordinal)).ToArray();
        var levels = new (string Name, double Rms, float Peak)[presets.Length];
        Parallel.For(0, presets.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            using var e = new Nota.Engine.Engine();
            var track = e.Tracks.AddInstrument(InstrumentKind.Basalt);
            string failed = catalog.ApplyInPlace(track, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), presets[i].Id, -1);
            // A bass one note low, anything else a chord.
            int[] notes = presets[i].Category == "Bass" ? [33] : [57, 60, 64];
            var v = Play(e, track, notes, 3);
            // Its loudest 400 ms: a pluck is not quieter than a pad for being over sooner.
            double rms = Math.Sqrt(v.Chunk(Rate * 2 / 5).Max(part => part.Average(x => (double)x * x)));
            levels[i] = (presets[i].DisplayName, failed.Length > 0 || !v.All(float.IsFinite) ? double.NaN : 20 * Math.Log10(rms + 1e-9), v.Max(Math.Abs));
        });
        var off = levels.Where(l => !(l.Rms is > -24 and < -15 && l.Peak < 0.9)).Select(l => $"{l.Name} {l.Rms:0.0} dB, peak {l.Peak:0.00}").ToArray();
        yield return (presets.Length == 16 && off.Length == 0, $"Basalt's {presets.Length} factory presets load and play at one level, none over the top ({string.Join("; ", off)})");

        string dir = Directory.CreateTempSubdirectory("nota-basalt-").FullName;
        try { yield return (Recall(Path.Combine(dir, "recall.nota")), "Basalt keeps every parameter through save and reload"); }
        finally { try { Directory.Delete(dir, true); } catch { } }
        foreach (var r in Mcp()) yield return r;
    }

    private static bool Shows(InstrumentEdit edit, int parameter, float value, string text)
    {
        edit.Set(parameter, value);
        return edit.Text(parameter).Equals(text, StringComparison.OrdinalIgnoreCase);
    }

    // ---- what the card draws ------------------------------------------------------------------

    private static IEnumerable<(bool, string)> Drawn()
    {
        // One plain oscillator, everything open.
        (string, double)[] plain = [("o1level", 0.35), ("f1cut", 1), ("f1reso", 0), ("e1a", 0), ("e1d", 1), ("e1s", 1), ("r1src", 0)];
        const double hz = 110;
        var wrong = new List<string>();
        foreach (int table in Enumerable.Range(0, BasaltShapes.Tables))
            foreach (double position in new[] { 0.0, 0.4, 1.0 })
            {
                double[] heard = Partials(Sound([.. plain, ("o1table", table / 4.0), ("o1pos", position)]), hz, 12);
                double[] drawn = Cycle(table, 0, position, 0);
                if (Farthest(heard, drawn) > 0.06) wrong.Add($"table {table} at {position}: {Farthest(heard, drawn):0.00}");
            }
        yield return (wrong.Count == 0, $"The card draws the waves the engine plays ({string.Join("; ", wrong)})");

        wrong.Clear();
        foreach (int mode in Enumerable.Range(0, 3))
        {
            double[] heard = Partials(Sound([.. plain, ("o1table", 0.75), ("o1mode", mode / 2.0), ("o1shape", 0.5)]), hz, 12);
            double[] drawn = Cycle(3, mode, 0, 0.5);
            if (Farthest(heard, drawn) > 0.08) wrong.Add($"mode {mode}: {Farthest(heard, drawn):0.00}");
        }
        yield return (wrong.Count == 0, $"and what Shape does to them ({string.Join("; ", wrong)})");

        wrong.Clear();
        double[] open = Partials(Sound(plain), hz, 40);
        foreach (int type in Enumerable.Range(0, 5))
            foreach (var (cut, reso) in new[] { (0.5, 0.0), (0.45, 0.5) })
            {
                double[] heard = Partials(Sound([.. plain, ("f1type", type / 4.0), ("f1cut", cut), ("f1reso", reso)]), hz, 40);
                for (int n = 1; n <= 40; n++)
                {
                    double drawn = 20 * Math.Log10(BasaltShapes.FilterGain(type, n * hz, cut, reso)), was = 20 * Math.Log10(heard[n - 1] / open[n - 1]);
                    if (drawn > -30 && Math.Abs(drawn - was) > 2) { wrong.Add($"type {type}, {n * hz:0} Hz: {was:0.0} drawn {drawn:0.0}"); break; }
                }
            }
        yield return (wrong.Count == 0, $"The card draws what the filters let through ({string.Join("; ", wrong)})");

        wrong.Clear();
        double[] steps = [1, 0.2, 0.6, 0, 0.9, 0.3, 0.7, 0.1, 0.8, 0.4, 0.5, 1, 0, 0.6, 0.2, 0.9];
        var set = new List<(string, double)>(plain) { ("e2a", 0.35), ("e2d", 0.45), ("e2s", 0.3), ("e2r", 0.3), ("e3a", 0.2), ("e3d", 0.3), ("e3s", 0.2), ("e3loop", 1),
            ("m1blend", 0.4), ("m1rate", 0.5), ("m2kind", 0.5), ("m2rate", 0), ("m2glide", 0), ("m3kind", 1), ("m3rate", 0.25) };
        for (int i = 0; i < 16; i++) { set.Add(($"m2s{i + 1}", steps[i])); set.Add(($"m3p{i + 1}", i % 7 / 6.0)); }
        using (var e = Ready(set, out var track))
        {
            e.Transport.SetBpm(120);
            track.Clips.AddMidi(0, 8);
            float[] block = new float[128], scope = new float[ScopeSize];
            e.RenderOffline(block, 64, Rate);
            e.Transport.Seek(0);
            e.Transport.Play();
            e.Midi.NoteOn(track, Note, 0.8f);
            double T(string id) => BasaltShapes.Seconds(set.Single(v => v.Item1 == id).Item2);
            for (int b = 1; b <= 1400; b++)
            {
                e.RenderOffline(block, 64, null);
                if (b % 20 != 0) continue;
                track.ReadInstrumentScope(scope);
                double beat = scope[0], t = b * 64.0 / Rate;
                void Near(int source, double drawn, double room, string name) { if (Math.Abs(scope[4 + source] - drawn) > room) wrong.Add($"{name} at {t:0.00} s: {scope[4 + source]:0.000} drawn {drawn:0.000}"); }
                Near(2, BasaltShapes.Envelope(T("e2a"), T("e2d"), 0.3, T("e2r"), false, t, 99), 0.03, "envelope");
                Near(3, BasaltShapes.Envelope(T("e3a"), T("e3d"), 0.2, 1, true, t, 99), 0.08, "looped envelope");
                // Away from a step's edge, where one side has moved on already.
                double sixteenth = beat / 0.25 % 1, eighth = beat / 0.25 % 1;
                Near(5, BasaltShapes.Lfo(0.4, beat % 1), beat % 1 is > 0.02 and < 0.98 ? 0.03 : 1, "LFO");
                if (sixteenth is > 0.05 and < 0.95) Near(6, steps[(int)(beat / 0.25) % 16], 0.03, "steps");
                if (eighth is > 0.05 and < 0.95 && Math.Abs(eighth - 0.5) > 0.05) Near(7, BasaltShapes.Phrase((int)(beat / 0.25) % 16 % 7, eighth), 0.05, "phrase");
            }
        }
        yield return (wrong.Count == 0, $"The card draws the envelopes and movers as they run ({wrong.Count}: {string.Join("; ", wrong.Take(4))})");
    }

    private static Nota.Engine.Engine Ready(IEnumerable<(string Id, double Value)> values, out Track track)
    {
        var e = new Nota.Engine.Engine();
        track = e.Tracks.AddInstrument(InstrumentKind.Basalt);
        var edit = track.Devices.EditInstrument()!;
        var at = Enumerable.Range(0, edit.Count).ToDictionary(edit.Id);
        foreach (var (id, value) in values) edit.Set(at[id], (float)value);
        return e;
    }

    // The left side of one held note, from a moment in: a second of it.
    private static float[] Sound(IEnumerable<(string, double)> values)
    {
        using var e = Ready(values, out var track);
        return Play(e, track, [Note], 1.2).Where((_, i) => i % 2 == 0).Skip(Rate / 5).ToArray();
    }

    private static float[] Play(Nota.Engine.Engine e, Track track, int[] notes, double seconds)
    {
        float[] block = new float[1024], result = new float[(int)(seconds * Rate) * 2];
        e.Transport.SetBpm(120);
        e.RenderOffline(block, 512, Rate);
        e.Transport.Seek(0);
        e.Transport.Play();
        foreach (int n in notes) e.Midi.NoteOn(track, n, 0.8f);
        for (int at = 0; at < result.Length; at += block.Length)
        {
            int n = Math.Min(block.Length, result.Length - at);
            e.RenderOffline(block, n / 2, null);
            Array.Copy(block, 0, result, at, n);
        }
        return result;
    }

    // The partials of a drawn wave: eight cycles of it, so that the window keeps them apart.
    private static double[] Cycle(int table, int mode, double position, double shape)
    {
        var cycles = Enumerable.Range(0, 8 * 2048).Select(i => (float)BasaltShapes.Wave(table, mode, i / 2048.0, position, shape)).ToArray();
        return Enumerable.Range(1, 12).Select(n => Magnitude(cycles, n / 2048.0)).ToArray();
    }

    private static double[] Partials(float[] sound, double hz, int count) => Enumerable.Range(1, count).Select(n => Magnitude(sound, n * hz / Rate)).ToArray();

    private static double Magnitude(float[] x, double cyclesPerSample)
    {
        double re = 0, im = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double w = 0.5 - 0.5 * Math.Cos(Math.Tau * i / x.Length), a = Math.Tau * cyclesPerSample * i;
            re += w * x[i] * Math.Cos(a);
            im += w * x[i] * Math.Sin(a);
        }
        return Math.Sqrt(re * re + im * im);
    }

    // The largest difference of two sets of partials, each against its strongest.
    private static double Farthest(double[] a, double[] b)
    {
        double p = a.Max(), q = b.Max();
        return a.Zip(b).Max(v => Math.Abs(v.First / p - v.Second / q));
    }

    // ---- save and assistant ----------------------------------------------------------------------

    private static bool Recall(string bundle)
    {
        using var e = new Nota.Engine.Engine();
        var edit = e.Tracks.AddInstrument(InstrumentKind.Basalt).Devices.EditInstrument()!;
        var values = new float[Params];
        for (int i = 0; i < Params; i++)
        {
            edit.Set(i, edit.Get(i) > 0.5f ? 0 : 1);
            values[i] = edit.Get(i);
        }
        ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), []), bundle, e.Audio);
        using var restored = new Nota.Engine.Engine();
        var warnings = ProjectService.Apply(ProjectService.Load(bundle), restored.Project(), bundle);
        return warnings.Count == 0 && restored.Tracks.TryGetSnapshot(0, out var track) && restored.Tracks.FindById(track.Id)?.Devices.EditInstrument() is { Kind: 21 } back
            && Enumerable.Range(0, Params).All(i => back.Get(i) == values[i]);
    }

    private static IEnumerable<(bool, string)> Mcp()
    {
        using var e = new Nota.Engine.Engine();
        var services = new ServiceCollection();
        AssistantToolTests.AddCapabilities(services, e);
        services.AddSingleton<Nota.Mcp.IEngineDispatch>(new SyncDispatch());
        services.AddSingleton<Nota.Mcp.IArrangementRefresh>(new NoRefresh());
        using var sp = services.BuildServiceProvider();
        var tools = ActivatorUtilities.CreateInstance<BasaltTools>(sp);
        var track = e.Tracks.AddInstrument(InstrumentKind.Basalt);
        string made = tools.SetBasalt(track.Id, "move 1", "Filter 1 · Cutoff", 40).Result, same = tools.SetBasalt(track.Id, "Move 1", "f1cut", -20).Result;
        string bad = tools.SetBasalt(track.Id, "Move 9", "f1cut").Result, nowhere = tools.SetBasalt(track.Id, "Env 2", "volume").Result;
        var routes = tools.ReadBasalt(track.Id).Result!.Routes;
        yield return (!made.StartsWith("error") && !same.StartsWith("error") && bad.StartsWith("error") && nowhere.StartsWith("error")
            && routes.Length == 2 && routes[1] is { Source: "Move 1", Target: "Filter 1 · Cutoff" } r && Math.Abs(r.DepthPercent + 20) < 0.1,
            $"An assistant connects by name; a pair that is there takes the new depth ({made} | {same} | {bad} | {nowhere})");
        string gone = tools.SetBasalt(track.Id, "Move 1", "f1cut", 0).Result;
        yield return (tools.ReadBasalt(track.Id).Result!.Routes.Length == 1 && gone.EndsWith("removed"), $"and depth 0 takes it away ({gone})");

        int added = ActivatorUtilities.CreateInstance<InstrumentTools>(sp).AddInstrumentTrack(21).Result;
        yield return (e.Tracks.FindById(added)?.Devices.InstrumentKind == 21, "An assistant's new Basalt track has Basalt on it");

        var devices = ActivatorUtilities.CreateInstance<DeviceInterfaceTools>(sp);
        var state = devices.GetDeviceState(new DeviceRef(track.Id, "instrument")).Result;
        var node = JsonSerializer.SerializeToNode(state.Readouts, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.AsObject();
        string[] readouts = ["summary", "activeVoices", "oscillators", "filters", "movers", "effects", "routes", "macros", "guide"];
        var missing = readouts.Where(k => node is null || !node.ContainsKey(k)).ToArray();
        yield return (state.Identity.Profile == "nota-basalt" && missing.Length == 0, $"Basalt's MCP state has its profile and every readout ({string.Join(", ", missing)})");
    }
}
