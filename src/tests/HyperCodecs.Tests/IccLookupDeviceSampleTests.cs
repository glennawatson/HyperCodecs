// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Samples a reverse lookup table into every possible partial group of device channels.</summary>
public sealed class IccLookupDeviceSampleTests
{
    /// <summary>The number of profile connection space axes.</summary>
    private const int Axes = 3;

    /// <summary>The comparison tolerance.</summary>
    private const float Tolerance = 0.0001F;

    /// <summary>The code step between neighbouring output channels.</summary>
    private const int ChannelStep = 16;

    /// <summary>The code step along the first axis.</summary>
    private const int RedStep = 64;

    /// <summary>The code step along the second axis.</summary>
    private const int GreenStep = 32;

    /// <summary>The code step along the third axis.</summary>
    private const int BlueStep = 16;

    /// <summary>The coordinates sampled for every channel count.</summary>
    private static readonly float[][] Points =
    [
        [0, 0, 0],
        [1, 1, 1],
        [0.5F, 0.25F, 0.75F],
        [1, 0, 0.5F],
    ];

    /// <summary>Checks that a linear table is reproduced for one through seven device channels.</summary>
    /// <param name="channels">The number of device channels.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(0x02)]
    [Arguments(0x03)]
    [Arguments(0x04)]
    [Arguments(0x05)]
    [Arguments(0x06)]
    [Arguments(0x07)]
    public async Task SampleDevice_LinearTable_ReproducesTheLinearFunction(int channels)
    {
        var matches = true;
        foreach (var point in Points)
        {
            matches &= SampleMatches(channels, point);
        }

        await Assert.That(matches).IsTrue();
    }

    /// <summary>Compares the interpolated device values with the linear function at one point.</summary>
    /// <param name="channels">The number of device channels.</param>
    /// <param name="point">The three normalized coordinates.</param>
    /// <returns>Whether every channel matches.</returns>
    private static bool SampleMatches(int channels, float[] point)
    {
        var values = new byte[(1 << Axes) * channels];
        for (var node = 0; node < 1 << Axes; node++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                values[(node * channels) + channel] = (byte)((channel * ChannelStep) + (((node >> 2) & 1) * RedStep) + (((node >> 1) & 1) * GreenStep) + ((node & 1) * BlueStep));
            }
        }

        var device = new float[channels];
        var grid = new IccLookupGrid(values, 1, 0x02, []);
        IccLookupColorLookupTable.SampleDevice(grid, Vector128.Create(point[0], point[1], point[Axes - 1], 0), device);
        for (var channel = 0; channel < channels; channel++)
        {
            var expected = ((channel * ChannelStep) + (point[0] * RedStep) + (point[1] * GreenStep) + (point[Axes - 1] * BlueStep)) / byte.MaxValue;
            if (Math.Abs(device[channel] - expected) > Tolerance)
            {
                return false;
            }
        }

        return true;
    }
}
