// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Displays;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Mcp.Devices;
using Nota.Mcp.Tools;

namespace Nota.SmokeTest;

// Nota Pump (specs/152): kind 32 on a real track, end to end through the engine.
internal static class PumpTests
{
    private const int Rate = 48000, Kind = 32, Params = 10, Beat = Rate / 2;
    private const int DryWet = 0, Curve = 1, Slope = 2, Length = 3, Trigger = 4;

    public static IEnumerable<(bool, string)> Run()
    {
        string dir = Directory.CreateTempSubdirectory("nota-pump-").FullName;
        try
        {
            string tone = Path.Combine(dir, "tone.wav"), kicks = Path.Combine(dir, "kicks.wav");
            WavWriter.WriteStereo(tone, 4, Rate, i => { double x = .4 * Math.Sin(Math.Tau * 220 * i / Rate); return (x, x); });
            TransientTests.WriteHits(kicks);

            using (var engine = new Nota.Engine.Engine())
            {
                var track = engine.Tracks.AddAudio();
                int device = track.Devices.AddAudioEffectIndex(Kind);
                yield return (device >= 0 && track.Devices.GetAudioEffectBuiltinKind(device) == Kind
                    && track.Devices.GetAudioEffectParameterCount(device) == Params
                    && track.Devices.GetAudioEffectParameterName(device, DryWet) == "Dry/Wet"
                    && track.Devices.GetAudioEffectParameterName(device, Trigger) == "Trigger",
                    "Pump inserts on an audio track with its 10 parameters");
                if (device < 0) yield break;
                var wrong = new List<string>();
                for (int curve = 0; curve < PumpCurves.Count; curve++)
                    foreach (float slope in new[] { -60f, 0f, 45f })
                    {
                        track.Devices.SetAudioEffectParameter(device, Curve, curve);
                        track.Devices.SetAudioEffectParameter(device, Slope, slope);
                        var points = track.Devices.GetAudioEffectText(device, 2).Split(' ')
                            .Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                        // The engine reads a 1024-point table, so a gate's edge may sit one point away.
                        bool same = points.Length == 33 && Enumerable.Range(1, 31).All(i =>
                        {
                            double lo = double.MaxValue, hi = double.MinValue;
                            for (int k = -2; k <= 2; k++)
                            {
                                double g = PumpCurves.Gain(curve, i / 32.0 + k / 1024.0, slope);
                                lo = Math.Min(lo, g);
                                hi = Math.Max(hi, g);
                            }
                            return points[i] >= lo - .004 && points[i] <= hi + .004;
                        });
                        if (!same) wrong.Add($"{curve} at {slope}");
                    }
                yield return (wrong.Count == 0, $"The card draws the sixteen curves the engine plays ({string.Join(", ", wrong)})");
                var copy = engine.Tracks.Duplicate(track);
                yield return (copy?.Devices.GetAudioEffectParameter(device, Slope) == 45f, "Pump's settings go with a duplicated track");
            }

            // Levels are read against the plain track, so its fader and pan law drop out.
            var plain = Render(tone, null, null);
            float full = Peak(plain, Beat, 700);
            var off = Render(tone, null, [(DryWet, 0f)]);
            yield return (full > .1f && plain.Zip(off).All(v => Math.Abs(v.First - v.Second) < 1e-5f), "Dry/wet 0 leaves the tone alone");
            var pumped = Render(tone, null, []);
            bool onBeat = Enumerable.Range(1, 6).All(b => Peak(pumped, b * Beat + 200, 700) < .07f * full && Peak(pumped, b * Beat + Beat * 8 / 10, 2000) > .97f * full);
            yield return (pumped.All(float.IsFinite) && onBeat, "Pump ducks a held tone on every beat and brings it back between them");

            // The kicks sit half a beat late, so only Audio can find them.
            var follow = Render(tone, kicks, [(Trigger, 1f), (Curve, 1f)]);
            string heard = string.Join(" ", Enumerable.Range(2, 10).Select(k => NotaPercent(Peak(follow, k * Beat / 2 + 400, 500) / full)));
            bool onHit = Enumerable.Range(1, 2).All(b => Peak(follow, b * Beat + Beat / 2 + 400, 500) < .15f * full && Peak(follow, b * Beat + 400, 500) > .95f * full);
            yield return (onHit, $"Trigger Audio ducks on another track's hits instead of the beat ({heard})");

            var catalog = new FactoryPresetCatalog();
            var presets = catalog.All().Where(p => p.Id.StartsWith("pump/", StringComparison.Ordinal)).ToArray();
            var bad = presets.Where(p => !PresetPlays(tone, catalog, p.Id)).Select(p => p.DisplayName).ToArray();
            yield return (presets.Length == 16 && bad.Length == 0, $"Pump's {presets.Length} factory presets load and play ({string.Join(", ", bad)})");
            yield return (Recall(Path.Combine(dir, "recall.nota")), "Pump keeps every parameter and its source through save and reload");
            foreach (var r in Mcp()) yield return r;
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static string NotaPercent(double v) => Math.Round(v * 100).ToString(CultureInfo.InvariantCulture);

    private static float Peak(float[] v, int from, int frames)
    {
        float p = 0;
        for (int i = from; i < from + frames; i++) p = Math.Max(p, Math.Abs(v[2 * i]));
        return p;
    }

    private static float[] Render(string file, string? key, (int Slot, float Value)[]? edits)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var track = e.Tracks.AddAudio();
        track.Clips.AddAudio(file, 0);
        if (edits is null) return Play(e, Rate * 7 / 2);
        int device = track.Devices.AddAudioEffectIndex(Kind);
        foreach (var (slot, value) in edits) track.Devices.SetAudioEffectParameter(device, slot, value);
        if (key is not null)
        {
            var source = e.Tracks.AddAudio();
            source.Clips.AddAudio(key, .5);
            // The key goes to Pump alone: a source tapped before its fader still drives it.
            track.Devices.SetAudioEffectSidechainKey(device, source.Id, SidechainKey.WholeTrack);
            track.Devices.SetAudioEffectSidechainTapPre(device, true);
            source.SetVolume(0f);
        }
        return Play(e, Rate * 7 / 2);
    }

    private static bool PresetPlays(string file, FactoryPresetCatalog catalog, string id)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var track = e.Tracks.AddAudio();
        track.Clips.AddAudio(file, 0);
        int device = track.Devices.AddAudioEffectIndex(Kind);
        if (catalog.ApplyInPlace(track, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), id, device).Length != 0) return false;
        var v = Play(e, Rate * 2);
        return v.All(float.IsFinite) && v.Max(Math.Abs) is > .1f and <= .45f;
    }

    private static float[] Play(Nota.Engine.Engine e, int frames)
    {
        float[] result = new float[frames * 2], block = new float[512];
        e.RenderOffline(block, 256, Rate);
        e.Transport.Seek(0);
        e.Transport.Play();
        for (int i = 0; i < frames; i += 256)
        {
            int n = Math.Min(256, frames - i);
            e.RenderOffline(block, n, null);
            Array.Copy(block, 0, result, 2 * i, n * 2);
        }
        return result;
    }

    private static bool Recall(string bundle)
    {
        float[] values = [70, 9, -25, 2, 1, 35, 1, 1, 220, 1];
        using var e = new Nota.Engine.Engine();
        var target = e.Tracks.AddAudio();
        var key = e.Tracks.AddAudio();
        int slot = target.Devices.AddAudioEffectIndex(Kind);
        for (int i = 0; i < values.Length; i++) target.Devices.SetAudioEffectParameter(slot, i, values[i]);
        if (target.Devices.SetAudioEffectSidechainKey(slot, key.Id, SidechainKey.WholeTrack) != 0) return false;
        ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), []), bundle, e.Audio);
        using var restored = new Nota.Engine.Engine();
        var warnings = ProjectService.Apply(ProjectService.Load(bundle), restored.Project(), bundle);
        return warnings.Count == 0 && restored.Tracks.TryGetSnapshot(0, out var track) && restored.Tracks.TryGetSnapshot(1, out var source)
            && restored.Tracks.FindById(track.Id)?.Devices is { } devices && devices.GetAudioEffectSidechainSource(slot) == source.Id
            && Enumerable.Range(0, values.Length).All(i => devices.GetAudioEffectParameter(slot, i) == values[i]);
    }

    private static IEnumerable<(bool, string)> Mcp()
    {
        using var e = new Nota.Engine.Engine();
        var services = new ServiceCollection();
        AssistantToolTests.AddCapabilities(services, e);
        services.AddSingleton<Nota.Mcp.IEngineDispatch>(new SyncDispatch());
        services.AddSingleton<Nota.Mcp.IArrangementRefresh>(new NoRefresh());
        using var sp = services.BuildServiceProvider();
        var tools = ActivatorUtilities.CreateInstance<DeviceInterfaceTools>(sp);
        var track = e.Tracks.AddAudio();
        int device = track.Devices.AddAudioEffectIndex(Kind);
        var at = new DeviceRef(track.Id, "audio", device);
        tools.SetDeviceParams(at, raw: [new DeviceInterfaceTools.RawEdit(Index: Curve, Value: 13f), new DeviceInterfaceTools.RawEdit(Index: Length, Value: 2f)]).Wait();
        var state = tools.GetDeviceState(at).Result;
        var node = JsonSerializer.SerializeToNode(state.Readouts, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.AsObject();
        string[] readouts = ["summary", "live", "curve", "length", "trigger", "gainDb", "lowestDb", "inputDb", "outputDb", "keyDb", "externalKey",
            "keySourceTrackId", "hits", "playing", "bpm", "barBeats", "beat", "bar"];
        var missing = readouts.Where(r => node is null || !node.ContainsKey(r)).ToArray();
        yield return (state.Identity.Profile == "nota-pump" && missing.Length == 0 && state.Summary.Length > 0,
            $"Pump's MCP state has the nota-pump profile and every readout ({string.Join(", ", missing)})");
        yield return ((string?)node?["curve"] == "Stairs" && (string?)node?["length"] == "1/2", "Pump takes MCP raw edits and names the curve back");
    }
}
