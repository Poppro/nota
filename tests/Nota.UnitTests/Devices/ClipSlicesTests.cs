// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Instruments;
using Xunit;

namespace Nota.UnitTests.Devices;

public sealed class ClipSlicesTests
{
    private const int PerBeat = 1000;

    private static float[] Loud(double beats) => Enumerable.Repeat(0.5f, (int)(beats * PerBeat)).ToArray();

    [Theory]
    [InlineData(2, 4)]
    [InlineData(1, 8)]
    [InlineData(0.5, 16)]
    [InlineData(0.25, 32)]
    public void AClipOnTheGridIsCutIntoEqualSlices(double step, int count)
    {
        var slices = ClipSlices.OnGrid(Loud(8), 12, 8, step);
        Assert.Equal(count, slices.Count);
        Assert.All(slices, s => Assert.Equal(step * PerBeat, s.End - s.Start));
        Assert.Equal((0, 8 * PerBeat), (slices[0].Start, slices[^1].End));
    }

    [Fact]
    public void AQuietLeadInIsLeftOutSoTheFirstSliceStartsOnTheBeat()
    {
        var mono = Loud(4.1);
        Array.Clear(mono, 0, 100);
        var slices = ClipSlices.OnGrid(mono, 11.9, 4.1, 1);
        Assert.Equal([(100, 1100), (1100, 2100), (2100, 3100), (3100, 4100)], slices);
    }

    [Fact]
    public void ALeadInWithSoundInItIsKept()
        => Assert.Equal((0, 100), ClipSlices.OnGrid(Loud(4.1), 11.9, 4.1, 1)[0]);

    [Fact]
    public void AClipThatStartsOffTheGridIsStillCutOnIt()
        => Assert.Equal([(0, 500), (500, 1500), (1500, 2250)], ClipSlices.OnGrid(Loud(2.25), 4.5, 2.25, 1));

    [Fact]
    public void SlicesCoverTheClipWithoutGapsAtAnyLength()
    {
        for (double start = 0; start < 2; start += 0.13)
            for (double beats = 0.05; beats < 5; beats += 0.37)
            {
                var slices = ClipSlices.OnGrid(Loud(beats), start, beats, 0.5);
                Assert.Equal(0, slices[0].Start);
                Assert.Equal((int)(beats * PerBeat), slices[^1].End);
                for (int i = 1; i < slices.Count; i++) Assert.Equal(slices[i - 1].End, slices[i].Start);
            }
    }

    [Fact]
    public void NothingToCutGivesNoSlices()
    {
        Assert.Empty(ClipSlices.OnGrid([], 0, 4, 1));
        Assert.Empty(ClipSlices.OnGrid(Loud(1), 0, 0, 1));
        Assert.Empty(ClipSlices.OnGrid(Loud(1), 0, double.NaN, 1));
    }

    [Fact]
    public void CutsAtSoundsStartWithTheClipAndTooFewGiveSixteen()
    {
        Assert.Equal([(0, 3000), (3000, 6000), (6000, 9000)], ClipSlices.AtCuts([3000, 6000], 9000, 48000));
        Assert.Equal(16, ClipSlices.AtCuts([], 16000, 48000).Count);
    }
}
