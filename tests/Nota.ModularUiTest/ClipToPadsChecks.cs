// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Engine;
using Nota.Presentation;

// "Convert → Slice to new MIDI track" and "Drums to new MIDI track": every pad they make sounds when
// its note is played, the notes start on the grid that was picked, and the source clip stays.
internal static class ClipToPadsChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        var window = new MainWindow { DataContext = vm };
        window.Show();
        pump();
        engine.Transport.SetBpm(120);
        var scratch = Directory.CreateTempSubdirectory("nota-pads-");
        try
        {
            // 8 beats at 120: a short tone twice a beat, so 16 sounds.
            string wav = Path.Combine(scratch.FullName, "hits.wav");
            const int frames = 48000 * 4;
            using (var writer = new BinaryWriter(File.Create(wav)))
            {
                writer.Write("RIFF"u8); writer.Write(36 + frames * 2); writer.Write("WAVEfmt "u8);
                writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(48000); writer.Write(96000); writer.Write((short)2); writer.Write((short)16);
                writer.Write("data"u8); writer.Write(frames * 2);
                for (int i = 0; i < frames; i++)
                    writer.Write((short)(20000 * Math.Exp(-(i % 12000) / 2500.0) * Math.Sin(i * 0.05)));
            }
            var audio = engine.Tracks.AddAudio();
            check(audio.Clips.AddAudio(wav, 4) >= 0, "the audio clip is there");
            var buf = new float[1024];
            engine.RenderOffline(buf, 512, 48000);

            Track? Convert(ClipConvertMode mode)
            {
                int before = engine.Tracks.Count;
                typeof(MainWindow).GetMethod("OnConvertClip", any)!.Invoke(window, [audio.Id, 0, mode]);
                for (var until = DateTime.UtcNow.AddSeconds(20); DateTime.UtcNow < until && !vm.StatusText.Contains('→');) { pump(); Thread.Sleep(5); }
                return engine.Tracks.Count == before + 1 ? engine.Tracks.At(before) : null;
            }
            float Peak(Track track, int note)
            {
                float peak = 0;
                engine.Midi.NoteOn(track, note, 0.9f);
                for (int i = 0; i < 20; i++) { engine.RenderOffline(buf, 512, null); foreach (float v in buf) peak = Math.Max(peak, Math.Abs(v)); }
                engine.Midi.NoteOff(track, note);
                for (int i = 0; i < 60; i++) engine.RenderOffline(buf, 512, null);
                return peak;
            }

            foreach (var (mode, name, step, count) in new[]
            {
                (ClipConvertMode.SliceHalf, "1/2", 2.0, 4), (ClipConvertMode.SliceQuarter, "1/4", 1.0, 8),
                (ClipConvertMode.SliceEighth, "1/8", 0.5, 16), (ClipConvertMode.SliceSixteenth, "1/16", 0.25, 32),
                (ClipConvertMode.Slice, "each sound", 0.5, 16), (ClipConvertMode.Drums, "drums", 0.0, 0),
            })
            {
                vm.StatusText = "";
                var rack = Convert(mode);
                var notes = rack?.Clips.GetNotes(0) ?? [];
                var pitches = notes.Select(n => n.Pitch).Distinct().ToArray();
                check(rack is not null && notes.Length > 0 && (count == 0 || notes.Length == count && pitches.Length == count),
                    $"{name}: {notes.Length} notes on {pitches.Length} pads ({vm.StatusText})");
                if (rack is null) continue;
                check(rack.Rack.ChainCount == pitches.Length && pitches.All(p => Enumerable.Range(0, rack.Rack.ChainCount).Any(c => rack.Rack.GetChainTriggerNote(c) == p)),
                    $"{name}: every note has its pad");
                var silent = pitches.Where(p => Peak(rack, p) < 0.01f).ToArray();
                // At 1/16 every other slice is the quiet tail of a tone, but still not nothing.
                check(silent.Length == 0, $"{name}: every pad sounds when it is played{(silent.Length > 0 ? " (silent: " + string.Join(" ", silent) + ")" : "")}");
                if (step > 0)
                    check(notes.OrderBy(n => n.StartBeat).Select((n, i) => Math.Abs(n.StartBeat - i * step)).Max() < 0.05, $"{name}: the notes start where the slices were");
                check(audio.Clips.TryGetSnapshot(0, out _), $"{name}: the audio clip stays");
                engine.Tracks.Remove(rack);
                pump();
            }

            // The transport takes its own message back when recording stops, and no one else's.
            void Say(string text) => ((Action<string>)typeof(TransportViewModel).GetField("Message", any)!.GetValue(vm.Transport)!)(text);
            Say("● Recording…");
            bool shown = vm.StatusText == "● Recording…";
            Say("");
            check(shown && vm.StatusText == "", "“Recording…” goes away when recording stops");
            Say("● Recording…"); vm.StatusText = "Saved"; Say("");
            check(vm.StatusText == "Saved", "a newer message stays");
        }
        finally
        {
            window.Close();
            pump();
            scratch.Delete(true);
        }
    }
}
