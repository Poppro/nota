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

// Nota Attic (specs/153): kind 33 on a real track, end to end through the engine.
internal static class AtticTests
{
    private const int Rate = 48000, Kind = 33, Params = 34;
    private const int Age = 0, DryWet = 1, Drive = 2, WarbleOn = 4, Wow = 5, Flutter = 6, Speed = 7, Uneven = 8, DustOn = 10, SamplerOn = 15, RoomOn = 24, ToneOn = 28;

    public static IEnumerable<(bool, string)> Run()
    {
        string dir = Directory.CreateTempSubdirectory("nota-attic-").FullName;
        try
        {
            string tone = Path.Combine(dir, "tone.wav");
            WavWriter.WriteStereo(tone, 4, Rate, i => { double x = .4 * Math.Sin(Math.Tau * 220 * i / Rate); return (x, x); });
            using (var engine = new Nota.Engine.Engine())
            {
                var track = engine.Tracks.AddAudio();
                int device = track.Devices.AddAudioEffectIndex(Kind);
                yield return (device >= 0 && track.Devices.GetAudioEffectBuiltinKind(device) == Kind
                    && track.Devices.GetAudioEffectParameterCount(device) == Params && track.Devices.GetAudioEffectParameterName(device, ToneOn) == "Tone On",
                    "Attic inserts on an audio track with its 34 parameters");
                if (device < 0) yield break;
                var wrong = new List<string>();
                foreach (var (age, wow, flutter, speed, uneven) in new[] { (100f, 45f, 20f, .8f, 55f), (200f, 85f, 55f, .2f, 100f), (60f, 100f, 0f, 3f, 0f) })
                {
                    foreach (var (slot, value) in new[] { (Age, age), (Wow, wow), (Flutter, flutter), (Speed, speed), (Uneven, uneven) })
                        track.Devices.SetAudioEffectParameter(device, slot, value);
                    var points = track.Devices.GetAudioEffectText(device, 2).Split(' ').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                    var drawn = new AtticMotion(AtticMotion.Amount(true, wow, age), AtticMotion.Amount(true, flutter, age), speed, uneven / 100);
                    if (points.Length != 33 || Enumerable.Range(0, 33).Any(i => Math.Abs(points[i] - drawn.Cents(i * .2)) > .02)) wrong.Add($"age {age}");
                }
                yield return (wrong.Count == 0, $"The card draws the wobble the engine plays ({string.Join(", ", wrong)})");
            }

            var plain = Render(tone, null);
            var dry = Render(tone, [(DryWet, 0f)]);
            yield return (plain.Zip(dry).All(v => Math.Abs(v.First - v.Second) < 1e-5f) && TransientTests.Peak(plain) > .1f, "Dry/wet 0 leaves the sound alone");
            var worn = Render(tone, []);
            yield return (worn.All(float.IsFinite) && worn.Zip(plain).Max(v => Math.Abs(v.First - v.Second)) > .05f, "Attic at its defaults changes the sound and stays finite");
            // Without the random dust, a passage is the same on every play.
            (int, float)[] still = [(DustOn, 0f)];
            var once = Render(tone, still);
            var again = Render(tone, still);
            yield return (once.Zip(again).All(v => v.First == v.Second), "Two renders wobble in the same places");

            var catalog = new FactoryPresetCatalog();
            var presets = catalog.All().Where(p => p.Id.StartsWith("attic/", StringComparison.Ordinal)).ToArray();
            float full = TransientTests.Peak(plain);
            var levels = presets.Select(p => (p.DisplayName, Level: PresetPeak(tone, catalog, p.Id) / full)).ToArray();
            var bad = levels.Where(l => l.Level is not (> .5f and < 1.8f)).Select(l => $"{l.DisplayName} {l.Level:0.00}").ToArray();
            yield return (presets.Length == 16 && bad.Length == 0, $"Attic's {presets.Length} factory presets load and play near the level they get ({string.Join(", ", bad)})");
            yield return (Recall(Path.Combine(dir, "recall.nota")), "Attic keeps every parameter through save and reload");
            foreach (var r in Mcp()) yield return r;
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static float[] Render(string file, (int Slot, float Value)[]? edits)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var track = e.Tracks.AddAudio();
        track.Clips.AddAudio(file, 0);
        if (edits is not null)
        {
            int device = track.Devices.AddAudioEffectIndex(Kind);
            foreach (var (slot, value) in edits) track.Devices.SetAudioEffectParameter(device, slot, value);
        }
        return Play(e, Rate * 2);
    }

    // The peak a preset renders, or 0 when it doesn't load or isn't finite.
    private static float PresetPeak(string file, FactoryPresetCatalog catalog, string id)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var track = e.Tracks.AddAudio();
        track.Clips.AddAudio(file, 0);
        int device = track.Devices.AddAudioEffectIndex(Kind);
        if (catalog.ApplyInPlace(track, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), id, device).Length != 0) return 0;
        var v = Play(e, Rate * 2);
        return v.All(float.IsFinite) ? TransientTests.Peak(v) : 0;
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
        using var e = new Nota.Engine.Engine();
        var chain = e.Tracks.AddAudio().Devices;
        int slot = chain.AddAudioEffectIndex(Kind);
        var values = new float[Params];
        for (int i = 0; i < Params; i++)
        {
            float a = chain.GetAudioEffectParameterMin(slot, i), b = chain.GetAudioEffectParameterMax(slot, i), at = chain.GetAudioEffectParameter(slot, i);
            chain.SetAudioEffectParameter(slot, i, b - a <= 1 ? 1 - at : a + (b - a) * .63f);
            values[i] = chain.GetAudioEffectParameter(slot, i);
            if (values[i] == at) return false;
        }
        ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), []), bundle, e.Audio);
        using var restored = new Nota.Engine.Engine();
        var warnings = ProjectService.Apply(ProjectService.Load(bundle), restored.Project(), bundle);
        return warnings.Count == 0 && restored.Tracks.TryGetSnapshot(0, out var track) && restored.Tracks.FindById(track.Id)?.Devices is { } devices
            && Enumerable.Range(0, Params).All(i => devices.GetAudioEffectParameter(slot, i) == values[i]);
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
        tools.SetDeviceParams(at, raw: [new DeviceInterfaceTools.RawEdit(Index: SamplerOn, Value: 0f), new DeviceInterfaceTools.RawEdit(Index: RoomOn, Value: 0f)]).Wait();
        var state = tools.GetDeviceState(at).Result;
        var node = JsonSerializer.SerializeToNode(state.Readouts, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.AsObject();
        string[] readouts = ["summary", "live", "stagesOn", "pitchCents", "tapeLevelDb", "behindMs", "stopping", "inputDb", "outputDb", "tapeSeconds"];
        var missing = readouts.Where(r => node is null || !node.ContainsKey(r)).ToArray();
        yield return (state.Identity.Profile == "nota-attic" && missing.Length == 0 && state.Summary.Length > 0,
            $"Attic's MCP state has the nota-attic profile and every readout ({string.Join(", ", missing)})");
        var on = node?["stagesOn"]?.AsArray().Select(v => (string?)v).ToArray() ?? [];
        yield return (on.SequenceEqual(["Warble", "Dust", "Tone"]), "Attic takes MCP raw edits and names the stages left on");
    }
}
