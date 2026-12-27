// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Instruments;
using Xunit;

namespace Nota.UnitTests.Devices;

public sealed class DelayDivisionsTests
{
    // What projects and factory presets saved before the faster values were added.
    [Theory]
    [InlineData(0.0, "1/16")]
    [InlineData(0.143, "1/8T")]
    [InlineData(0.286, "1/8")]
    [InlineData(0.429, "1/8.")]
    [InlineData(0.571, "1/4T")]
    [InlineData(0.714, "1/4")]
    [InlineData(0.857, "1/4.")]
    [InlineData(1.0, "1/2")]
    public void SavedValuesKeepTheirNote(double saved, string note)
        => Assert.Equal(note, DelayDivisions.Names[DelayDivisions.Index(saved)]);

    [Theory]
    [InlineData("1/16T", -1 / 7.0, 1 / 6.0)]
    [InlineData("1/32", -2 / 7.0, 1 / 8.0)]
    [InlineData("1/32T", -3 / 7.0, 1 / 12.0)]
    [InlineData("1/64", -4 / 7.0, 1 / 16.0)]
    public void FasterValuesGoOnBelowZero(string note, double value, double beats)
    {
        int k = Array.IndexOf(DelayDivisions.Names, note);
        Assert.Equal(value, DelayDivisions.Value(k), 6);
        Assert.Equal(beats, DelayDivisions.Beats[k], 9);
    }

    [Fact]
    public void EveryValueRoundTripsThroughTheParameterTheKnobAndTheGraph()
    {
        Assert.Equal(DelayDivisions.Names.Length, DelayDivisions.Beats.Length);
        for (int k = 0; k < DelayDivisions.Names.Length; k++)
        {
            float value = DelayDivisions.Value(k);
            Assert.Equal(k, DelayDivisions.Index(value));
            Assert.Equal(k, DelayDivisions.AtKnob(DelayDivisions.ToKnob(value)));
            Assert.Equal(k, DelayDivisions.Nearest(DelayDivisions.Beats[k]));
        }
        Assert.Equal(0, DelayDivisions.ToKnob(DelayDivisions.Value(0)));
        Assert.Equal(1, DelayDivisions.ToKnob(DelayDivisions.Value(99)));
        Assert.Equal(0, DelayDivisions.Index(-9));
    }

    [Fact]
    public void ThirtySecondsAt80BpmAre94Milliseconds()
        => Assert.Equal(93.75, DelayDivisions.Beats[Array.IndexOf(DelayDivisions.Names, "1/32")] * 60000 / 80, 6);

    [Theory]
    [InlineData("1/64", 2)]
    [InlineData("1/16T", 2)]
    [InlineData("1/16", 8)]
    [InlineData("1/2", 8)]
    public void TheWindowZoomsInOnlyForTheFasterValues(string note, double window)
        => Assert.Equal(window, DelayDivisions.WindowBeats(DelayDivisions.Beats[Array.IndexOf(DelayDivisions.Names, note)]));
}
