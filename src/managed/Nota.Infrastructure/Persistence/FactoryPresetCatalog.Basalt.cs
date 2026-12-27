// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The factory sounds of Nota Basalt (instrument kind 21, specs/154), written the way its card reads:
// percent for every knob, the pages in order, then what moves what. Slot 1 of the routes keeps the
// instrument's own mod wheel to Filter 1, so a sound's routes start at slot 2. A macro is a source
// from 0 up: a knob it moves is set to where the macro at zero leaves it.

using System;
using System.Collections.Generic;
using System.Globalization;
using Nota.Application.Displays;

namespace Nota.Infrastructure;

public sealed partial class FactoryPresetCatalog
{
    private const int Edge = 0, Throat = 1, Glass = 2, Reed = 3, Grit = 4;
    private const int Bent = 0, Synced = 1, Formant = 2;
    private const int Low24 = 0, Low12 = 1, Band = 2, High = 3, Notch = 4;
    private const int DriveFx = 1, CrushFx = 2, FoldFx = 3, RoomFx = 1, EchoFx = 2, ChorusFx = 3;
    private const int Sixteenth = 0, Eighth = 1, Quarter = 2, Half = 3, Whole = 4;
    private const int E1 = 1, E2 = 2, E3 = 3, M1 = 5, M2 = 6, M3 = 7, VelIn = 17, KeyIn = 18, Press = 20;

    private sealed class BasaltSound
    {
        // The words of BasaltParams.cpp that name a macro, in the engine's order.
        private static readonly string[] Words =
        [
            "Macro", "Growl", "Bite", "Open", "Dirt", "Wobble", "Air", "Room", "Width", "Bright", "Snap", "Space", "Shine", "Body", "Echo", "Soft",
            "Step", "Peak", "Edge", "Drive", "Tone", "Ring", "Detune", "Vowel", "Breath", "Glow", "Low", "Chorus", "Motion", "Attack", "Decay",
            "Release", "Noise", "Punch", "Warmth", "Metal", "Blend", "Speed", "Depth", "Grain", "Weight",
        ];

        private readonly List<(string Id, float Value)> _values = [];
        private int _route = 1;

        public (string Id, float Value)[] Values => [.. _values];

        private static string Id(FormattableString id) => id.ToString(CultureInfo.InvariantCulture);
        private BasaltSound Set(string id, double value) { _values.Add((id, (float)value)); return this; }
        private BasaltSound Percent(string id, double percent) => Set(id, percent / 100);
        private BasaltSound Pick(string id, int choice, int count) => Set(id, choice / (count - 1.0));

        public BasaltSound Osc(int n, int table, double position, double shape, double level, int mode = Bent, int semi = 0)
            => Pick(Id($"o{n}table"), table, 5).Percent(Id($"o{n}pos"), position).Percent(Id($"o{n}shape"), shape).Percent(Id($"o{n}level"), level)
                .Pick(Id($"o{n}mode"), mode, 3).Pick(Id($"o{n}semi"), semi + 24, 49);

        /// <summary><paramref name="pitch"/>: 0 = half the note, 1 = the note, then 2, 4 and 8 times.</summary>
        public BasaltSound Cross(int into, double bend, double ring, double move, int pitch)
            => Pick("xinto", into - 1, 3).Percent("xbend", bend).Percent("xring", ring).Percent("xmove", move).Pick("xpitch", pitch, 5);

        public BasaltSound Noise(double level, double colour = 50, double feedback = 0) => Percent("noise", level).Percent("colour", colour).Percent("feedback", feedback);

        public BasaltSound Filter(int n, int type, double cutoff, double reso, double drive = 0)
            => Pick(Id($"f{n}type"), type, 5).Percent(Id($"f{n}cut"), cutoff).Percent(Id($"f{n}reso"), reso).Percent(Id($"f{n}drive"), drive);

        public BasaltSound Path(double in2, double o) => Percent("in2", in2).Percent("out", o);

        public BasaltSound Env(int n, double a, double d, double s, double r, bool loop = false)
            => Percent(Id($"e{n}a"), a).Percent(Id($"e{n}d"), d).Percent(Id($"e{n}s"), s).Percent(Id($"e{n}r"), r).Set(Id($"e{n}loop"), loop ? 1 : 0);

        public BasaltSound Lfo(int n, int rate, double saw = 0) => Pick(Id($"m{n}kind"), 0, 3).Pick(Id($"m{n}rate"), rate, 5).Percent(Id($"m{n}blend"), saw);

        public BasaltSound Steps(int n, int rate, double glide, params int[] steps)
        {
            Pick(Id($"m{n}kind"), 1, 3).Pick(Id($"m{n}rate"), rate, 5).Percent(Id($"m{n}glide"), glide);
            for (int i = 0; i < steps.Length; i++) Percent(Id($"m{n}s{i + 1}"), steps[i]);
            return this;
        }

        /// <summary>Sixteen shapes: H old, F all, R ise, B ump, P luck, G ate, - rest.</summary>
        public BasaltSound Phrase(int n, int rate, string shapes)
        {
            Pick(Id($"m{n}kind"), 2, 3).Pick(Id($"m{n}rate"), rate, 5);
            for (int i = 0; i < shapes.Length; i++) Pick(Id($"m{n}p{i + 1}"), "HFRBPG-".IndexOf(shapes[i]), 7);
            return this;
        }

        public BasaltSound Move(int source, string target, double percent)
        {
            string slot = Id($"r{++_route}");
            return Set(slot + "src", BasaltRouting.SourceValue(source)).Set(slot + "dst", BasaltRouting.TargetValue(BasaltRouting.TargetOf(target)))
                .Set(slot + "amt", BasaltRouting.AmountValue(percent / 100));
        }

        public BasaltSound Macro(int n, string word, double value, params (string Target, double Percent)[] moves)
        {
            Percent(Id($"k{n}"), value).Pick(Id($"k{n}name"), Array.IndexOf(Words, word), Words.Length);
            foreach (var (target, percent) in moves) Move(BasaltRouting.Macro + n - 1, target, percent);
            return this;
        }

        public BasaltSound Insert(int n, int type, double amount, double tone = 50) => Pick(Id($"i{n}type"), type, 4).Percent(Id($"i{n}amt"), amount).Percent(Id($"i{n}tone"), tone);
        public BasaltSound Space(int n, int type, double amount, double size = 40) => Pick(Id($"s{n}type"), type, 4).Percent(Id($"s{n}amt"), amount).Percent(Id($"s{n}size"), size);
        public BasaltSound Eq(double low, double mid, double high) => Percent("eqlow", low).Percent("eqmid", mid).Percent("eqhigh", high);

        public BasaltSound Voice(double volume, int unison = 1, double detune = 20, double glide = 0, bool mono = false)
            => Percent("volume", volume).Set("unison", (unison - 1) / 7.0).Percent("detune", detune).Percent("glide", glide).Set("mono", mono ? 1 : 0);
    }

    private void Basalt(string name, BasaltSound sound) => Inst("basalt", 21, name, sound.Values);

    private void BasaltPresets()
    {
        Section("Bass");
        Basalt("Growl bass", new BasaltSound().Osc(1, Throat, 0, 22, 80, Formant).Osc(2, Edge, 35, 0, 62, Bent, -12).Osc(3, Reed, 60, 0, 30)
            .Cross(1, 0, 0, 0, 1).Noise(5, 50, 22).Filter(1, Low24, 34, 20, 45).Filter(2, Band, 58, 40).Path(55, 28)
            .Env(1, 1, 30, 80, 12).Env(2, 1, 35, 0, 15).Phrase(1, Quarter, "FF-PF-PPFF-BG-PR").Lfo(2, Quarter).Lfo(3, Whole, 60)
            .Move(M1, "f1cut", 34).Move(M1, "o1pos", 46).Move(E2, "xbend", 30).Move(M2, "f2cut", 24)
            .Macro(1, "Growl", 22, ("o1pos", 80)).Macro(2, "Bite", 17, ("f1reso", 70)).Macro(3, "Open", 14, ("f1cut", 70)).Macro(4, "Dirt", 56, ("i1amt", 80))
            .Macro(5, "Wobble", 37, ("xbend", 60)).Macro(6, "Air", 0, ("eqhigh", 40)).Macro(7, "Room", 13, ("s1amt", 90)).Macro(8, "Width", 14, ("unison", 100))
            .Insert(1, DriveFx, 0, 45).Space(1, RoomFx, 0, 25).Eq(62, 50, 55).Voice(55, 1, 14, 6, true));
        Basalt("Talking wobble", new BasaltSound().Osc(1, Throat, 10, 30, 85, Formant).Osc(2, Throat, 40, 10, 45, Formant, -12)
            .Cross(1, 8, 0, 20, 0).Noise(0, 50, 12).Filter(1, Low24, 28, 30, 35).Filter(2, Notch, 50, 30).Path(0, 40)
            .Env(1, 1, 30, 90, 10).Env(2, 1, 40, 0, 20).Lfo(1, Eighth).Lfo(2, Half, 30).Steps(3, Quarter, 40, 20, 60, 100, 40, 80, 30, 100, 10)
            .Move(M1, "f1cut", 42).Move(M1, "o1pos", 60).Move(M2, "o1shape", 30).Move(M3, "f2cut", 35)
            .Macro(1, "Vowel", 0, ("o1pos", 50), ("o2pos", 40)).Macro(2, "Open", 0, ("f1cut", 45)).Macro(3, "Dirt", 40, ("i1amt", 90)).Macro(4, "Bite", 0, ("xbend", 50))
            .Macro(5, "Width", 0, ("unison", 60)).Macro(6, "Weight", 20, ("eqlow", 40)).Insert(1, DriveFx, 0, 40).Eq(50, 55, 52).Voice(70, 1, 12, 8, true));
        Basalt("Reese wall", new BasaltSound().Osc(1, Edge, 0, 0, 75).Osc(2, Edge, 10, 12, 70, Bent, 0).Osc(3, Reed, 0, 0, 60, Bent, -12)
            .Filter(1, Low24, 42, 18, 40).Filter(2, Notch, 46, 20).Path(0, 55).Env(1, 2, 40, 90, 18).Lfo(1, Whole).Lfo(2, Whole, 100)
            .Move(M1, "f2cut", 45).Move(M2, "o2pos", 30)
            .Macro(1, "Open", 0, ("f1cut", 45)).Macro(2, "Detune", 30, ("detune", 80)).Macro(3, "Dirt", 25, ("i1amt", 80)).Macro(4, "Motion", 0, ("f2reso", 60))
            .Macro(5, "Low", 25, ("eqlow", 40)).Insert(1, DriveFx, 0, 35).Voice(54, 5, 20, 5, true));
        Basalt("Sub knock", new BasaltSound().Osc(1, Reed, 0, 0, 85, Bent, -12).Osc(2, Glass, 0, 0, 25)
            .Cross(1, 0, 0, 0, 1).Filter(1, Low12, 34, 10, 25).Path(0, 0).Env(1, 0, 42, 55, 14).Env(2, 0, 14, 0, 8)
            .Move(E2, "f1cut", 45).Move(E2, "xbend", 55).Move(VelIn, "f1cut", 15)
            .Macro(1, "Punch", 0, ("xbend", 45)).Macro(2, "Tone", 0, ("f1cut", 45)).Macro(3, "Warmth", 30, ("i1amt", 70)).Macro(4, "Weight", 15, ("eqlow", 40))
            .Insert(1, DriveFx, 0, 30).Voice(88, 1, 10, 0, true));
        Basalt("Metal bass", new BasaltSound().Osc(1, Grit, 20, 15, 75, Synced).Osc(2, Edge, 60, 0, 55, Bent, -12)
            .Cross(1, 15, 0, 20, 2).Noise(3, 70, 30).Filter(1, Low24, 40, 35, 55).Filter(2, High, 20, 20).Path(30, 25)
            .Env(1, 0, 34, 60, 12).Env(2, 0, 26, 0, 12).Steps(1, Sixteenth, 10, 100, 30, 70, 20, 90, 40, 60, 0, 100, 50, 30, 80, 20, 70, 40, 10)
            .Move(E2, "f1cut", 32).Move(M1, "o1pos", 40).Move(M1, "xring", 25)
            .Macro(1, "Metal", 0, ("xring", 80)).Macro(2, "Bite", 0, ("f1reso", 50)).Macro(3, "Open", 0, ("f1cut", 45)).Macro(4, "Dirt", 25, ("i1amt", 90))
            .Macro(5, "Grain", 0, ("i2amt", 90)).Insert(1, FoldFx, 0, 45).Insert(2, CrushFx, 0, 50).Eq(58, 50, 50).Voice(65, 1, 15, 4, true));

        Section("Leads");
        Basalt("Stepped lead", new BasaltSound().Osc(1, Grit, 0, 0, 75, Synced).Osc(2, Reed, 50, 0, 50).Osc(3, Edge, 0, 0, 35, Bent, -12)
            .Cross(2, 0, 0, 0, 2).Filter(1, Low12, 40, 10).Filter(2, Band, 60, 30).Path(70, 35)
            .Env(1, 1, 30, 70, 18).Env(2, 1, 25, 0, 15).Steps(1, Sixteenth, 8, 90, 20, 60, 10, 100, 35, 70, 0, 90, 20, 60, 45, 100, 10, 80, 30).Lfo(2, Half)
            .Move(M1, "f1cut", 30).Move(M1, "o1shape", 55).Move(M2, "o2pos", 40)
            .Macro(1, "Step", 43, ("o1shape", 70)).Macro(2, "Peak", 50, ("f1reso", 70)).Macro(3, "Edge", 50, ("o1pos", 80)).Macro(4, "Drive", 33, ("i2amt", 90))
            .Macro(5, "Tone", 17, ("f1cut", 70)).Macro(6, "Ring", 39, ("xring", 90)).Macro(7, "Echo", 38, ("s1amt", 90)).Macro(8, "Detune", 0, ("detune", 80))
            .Insert(1, CrushFx, 22, 40).Insert(2, DriveFx, 0, 55).Space(1, EchoFx, 0, 45).Voice(75, 4, 18));
        Basalt("Sync lead", new BasaltSound().Osc(1, Edge, 10, 20, 80, Synced).Osc(2, Edge, 0, 0, 45, Bent, -12)
            .Filter(1, Low12, 62, 20, 25).Path(0, 0).Env(1, 1, 30, 80, 22).Env(2, 2, 45, 20, 20).Lfo(1, Eighth)
            .Move(E2, "o1shape", 60).Move(E2, "f1cut", 15).Move(Press, "o1shape", 30)
            .Macro(1, "Bite", 0, ("o1shape", 40)).Macro(2, "Bright", 0, ("f1cut", 35)).Macro(3, "Drive", 25, ("i1amt", 90)).Macro(4, "Echo", 30, ("s1amt", 90))
            .Macro(5, "Room", 15, ("s2amt", 90)).Insert(1, DriveFx, 0, 55).Space(1, EchoFx, 0, 40).Space(2, RoomFx, 0, 40).Voice(65, 3, 16, 12, true));
        Basalt("Hollow lead", new BasaltSound().Osc(1, Reed, 15, 0, 100).Osc(2, Glass, 30, 0, 60, Bent, 12)
            .Cross(1, 6, 0, 0, 1).Noise(2, 80).Filter(1, Low12, 55, 12).Filter(2, Band, 55, 20).Path(100, 30)
            .Env(1, 6, 35, 75, 26).Env(2, 4, 40, 0, 20).Lfo(1, Quarter).Lfo(2, Whole)
            .Move(M2, "o1pos", 30).Move(E2, "f1cut", 18).Move(VelIn, "f1cut", 15)
            .Macro(1, "Soft", 0, ("f1cut", -35)).Macro(2, "Shine", 0, ("o2level", 50)).Macro(3, "Breath", 0, ("noise", 60)).Macro(4, "Chorus", 40, ("s1amt", 90))
            .Macro(5, "Echo", 25, ("s2amt", 90)).Space(1, ChorusFx, 0, 35).Space(2, EchoFx, 0, 50).Voice(95, 2, 14, 10));

        Section("Keys and plucks");
        Basalt("Wide pluck", new BasaltSound().Osc(1, Glass, 0, 0, 70).Osc(2, Edge, 10, 0, 50).Osc(3, Reed, 70, 0, 0, Bent, 12)
            .Cross(2, 0, 0, 0, 1).Filter(1, Low24, 0, 20).Filter(2, High, 22, 10).Path(0, 100)
            .Env(1, 0, 32, 0, 28).Env(2, 0, 24, 0, 20).Env(3, 0, 50, 30, 30).Lfo(1, Whole).Lfo(2, Quarter)
            .Move(E2, "f1cut", 42).Move(E2, "o1pos", 35).Move(M1, "o2pos", 30)
            .Macro(1, "Bright", 54, ("f1cut", 70)).Macro(2, "Snap", 43, ("o1pos", 70)).Macro(3, "Space", 42, ("s1amt", 90)).Macro(4, "Width", 71, ("unison", 100))
            .Macro(5, "Shine", 27, ("o3level", 80)).Macro(6, "Body", 0, ("eqlow", 45)).Macro(7, "Echo", 35, ("s2amt", 90)).Macro(8, "Soft", 0, ("f1cut", -50))
            .Space(1, RoomFx, 0, 55).Space(2, EchoFx, 0, 40).Eq(50, 50, 60).Voice(96, 1, 26));
        Basalt("Glass pluck", new BasaltSound().Osc(1, Glass, 45, 0, 75).Osc(2, Glass, 80, 0, 30, Bent, 12)
            .Cross(1, 5, 0, 10, 3).Filter(1, Low12, 58, 10).Path(0, 0).Env(1, 0, 40, 0, 38).Env(2, 0, 20, 0, 18)
            .Move(E2, "xbend", 25).Move(E2, "f1cut", 25).Move(VelIn, "f1cut", 20).Move(KeyIn, "o1pos", -20)
            .Macro(1, "Shine", 0, ("o2level", 50)).Macro(2, "Metal", 0, ("xring", 70)).Macro(3, "Decay", 0, ("f1cut", -30)).Macro(4, "Space", 45, ("s1amt", 90))
            .Macro(5, "Echo", 20, ("s2amt", 90)).Space(1, RoomFx, 0, 70).Space(2, EchoFx, 0, 55).Voice(75, 2, 10));
        Basalt("Short stab", new BasaltSound().Osc(1, Edge, 0, 0, 100).Osc(2, Reed, 30, 0, 66, Bent, 7).Osc(3, Edge, 40, 0, 54, Bent, -12)
            .Filter(1, Low24, 42, 25, 30).Path(0, 0).Env(1, 0, 24, 0, 16).Env(2, 0, 20, 0, 14)
            .Move(E2, "f1cut", 35).Move(VelIn, "f1cut", 20)
            .Macro(1, "Open", 0, ("f1cut", 45)).Macro(2, "Peak", 0, ("f1reso", 55)).Macro(3, "Width", 0, ("detune", 70)).Macro(4, "Room", 35, ("s1amt", 90))
            .Macro(5, "Dirt", 0, ("i1amt", 90)).Insert(1, DriveFx, 0, 55).Space(1, RoomFx, 0, 45).Voice(92, 6, 22));
        Basalt("Soft keys", new BasaltSound().Osc(1, Reed, 10, 0, 100).Osc(2, Glass, 20, 0, 50, Bent, 12)
            .Cross(1, 10, 0, 0, 1).Filter(1, Low12, 48, 5).Path(0, 0).Env(1, 0, 55, 35, 32).Env(2, 0, 28, 0, 20).Lfo(1, Quarter)
            .Move(E2, "xbend", 14).Move(VelIn, "f1cut", 25).Move(E2, "f1cut", 10)
            .Macro(1, "Bright", 0, ("f1cut", 40)).Macro(2, "Body", 0, ("eqlow", 35)).Macro(3, "Chorus", 45, ("s1amt", 90)).Macro(4, "Room", 25, ("s2amt", 90))
            .Space(1, ChorusFx, 0, 35).Space(2, RoomFx, 0, 55).Voice(100));

        Section("Pads");
        Basalt("Slow pad", new BasaltSound().Osc(1, Throat, 0, 0, 85, Formant).Osc(2, Glass, 40, 0, 0, Bent, 12).Osc(3, Edge, 20, 0, 60, Bent, -12)
            .Noise(0, 70).Filter(1, Low24, 14, 12).Filter(2, Notch, 50, 25).Path(20, 60)
            .Env(1, 45, 40, 85, 60).Env(2, 50, 60, 50, 60).Lfo(1, Whole).Lfo(2, Half, 20)
            .Move(M1, "o1pos", 40).Move(M2, "f2cut", 35).Move(E2, "f1cut", 18)
            .Macro(1, "Open", 46, ("f1cut", 70)).Macro(2, "Vowel", 31, ("o1pos", 80)).Macro(3, "Breath", 9, ("noise", 70)).Macro(4, "Width", 71, ("unison", 100))
            .Macro(5, "Glow", 40, ("o2level", 80)).Macro(6, "Low", 0, ("eqlow", 45)).Macro(7, "Room", 61, ("s2amt", 90)).Macro(8, "Chorus", 50, ("s1amt", 90))
            .Space(1, ChorusFx, 0, 35).Space(2, RoomFx, 0, 85).Voice(85, 1, 30));
        Basalt("Breath choir", new BasaltSound().Osc(1, Throat, 20, 0, 100).Osc(2, Throat, 55, 0, 72, Bent, 12)
            .Cross(1, 0, 0, 12, 1).Noise(12, 75).Filter(1, Low12, 52, 10).Filter(2, Band, 48, 30).Path(100, 45)
            .Env(1, 40, 50, 85, 55).Env(2, 48, 50, 60, 50).Lfo(1, Whole).Lfo(2, Whole, 40)
            .Move(M1, "o1pos", 22).Move(M2, "o2pos", 25).Move(M1, "f2cut", 20)
            .Macro(1, "Vowel", 0, ("o1pos", 50), ("o2pos", 35)).Macro(2, "Breath", 0, ("noise", 60)).Macro(3, "Bright", 0, ("f1cut", 40)).Macro(4, "Room", 55, ("s2amt", 90))
            .Macro(5, "Chorus", 45, ("s1amt", 90)).Space(1, ChorusFx, 0, 35).Space(2, RoomFx, 0, 90).Voice(100, 4, 18));
        Basalt("Moving glass", new BasaltSound().Osc(1, Glass, 20, 0, 65).Osc(2, Glass, 60, 20, 40, Bent, 7).Osc(3, Reed, 20, 0, 35, Bent, -12)
            .Cross(2, 0, 20, 0, 2).Filter(1, Low24, 50, 15).Filter(2, High, 15, 5).Path(0, 100)
            .Env(1, 35, 50, 80, 58).Steps(1, Half, 90, 10, 60, 30, 90, 50, 20, 80, 40, 100, 30, 70, 10, 60, 90, 20, 50).Lfo(2, Whole).Steps(3, Quarter, 60, 0, 40, 80, 20, 100, 60, 30, 70)
            .Move(M1, "o1pos", 55).Move(M3, "o2pos", 40).Move(M2, "f1cut", 20)
            .Macro(1, "Motion", 0, ("o2shape", 60)).Macro(2, "Open", 0, ("f1cut", 40)).Macro(3, "Ring", 0, ("xring", 60)).Macro(4, "Space", 55, ("s1amt", 90))
            .Macro(5, "Echo", 30, ("s2amt", 90)).Space(1, RoomFx, 0, 80).Space(2, EchoFx, 0, 60).Voice(70, 3, 20));
        Basalt("Gated chords", new BasaltSound().Osc(1, Edge, 15, 0, 0).Osc(2, Edge, 40, 0, 0, Bent, 12).Osc(3, Reed, 10, 0, 0, Bent, -12)
            .Filter(1, Low24, 50, 20, 20).Path(0, 0).Env(1, 5, 40, 95, 30).Phrase(1, Eighth, "GPGGPGPGGPGGPPGG").Lfo(2, Whole)
            .Move(M1, "o1level", 70).Move(M1, "o2level", 45).Move(M1, "o3level", 50).Move(M2, "f1cut", 25)
            .Macro(1, "Open", 0, ("f1cut", 40)).Macro(2, "Width", 0, ("detune", 60)).Macro(3, "Echo", 35, ("s1amt", 90)).Macro(4, "Room", 30, ("s2amt", 90))
            .Space(1, EchoFx, 0, 45).Space(2, RoomFx, 0, 60).Voice(70, 5, 20));
    }
}
