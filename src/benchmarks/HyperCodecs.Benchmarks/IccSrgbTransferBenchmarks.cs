// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Benchmarks;

/// <summary>
/// Measures quantizing linear sRGB colours spread over the encoded range and past both ends of the gamut, as colourful
/// printer data gives, where a branch on the value guesses wrong.
/// </summary>
public class IccSrgbTransferBenchmarks
{
    /// <summary>The colours per operation.</summary>
    private const int Colours = 4096;

    /// <summary>Red, green and blue.</summary>
    private const int ChannelsPerColour = 3;

    /// <summary>The colours in single precision, as the prepared lookup gives them.</summary>
    private readonly Vector128<float>[] _single = new Vector128<float>[Colours];

    /// <summary>The same channels in double precision, as the per-pixel transforms give them.</summary>
    private readonly double[] _double = new double[Colours * ChannelsPerColour];

    /// <summary>Prepares the colours outside each workload.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const uint Seed = 2_463_534_242;
        var state = Seed;
        for (var colour = 0; colour < Colours; colour++)
        {
            var red = Next(ref state);
            var green = Next(ref state);
            var blue = Next(ref state);
            _single[colour] = Vector128.Create(red, green, blue, 0);
            var channels = _double.AsSpan(colour * ChannelsPerColour, ChannelsPerColour);
            channels[0] = red;
            channels[1] = green;
            channels[^1] = blue;
        }
    }

    /// <summary>Encodes the colours with the vector clip and one comparison per channel the prepared lookup uses.</summary>
    /// <returns>A checksum that keeps the work alive.</returns>
    [Benchmark]
    public uint EncodeBlueGreenRed()
    {
        var sum = 0U;
        foreach (var colour in _single)
        {
            sum += IccSrgbTransfer.EncodeBlueGreenRed(colour);
        }

        return sum;
    }

    /// <summary>Encodes the same channels with the branching double encoder the per-pixel transforms use.</summary>
    /// <returns>A checksum that keeps the work alive.</returns>
    [Benchmark]
    public int EncodeDouble()
    {
        var sum = 0;
        foreach (var value in _double)
        {
            sum += IccSrgbTransfer.Encode(value);
        }

        return sum;
    }

    /// <summary>Steps a xorshift generator and spreads the result evenly in sRGB, with a fifth of values outside the gamut.</summary>
    /// <param name="state">The generator state.</param>
    /// <returns>A linear channel from about -0.03 to 1.3.</returns>
    private static float Next(ref uint state)
    {
        const int FirstShift = 13;
        const int SecondShift = 17;
        const int ThirdShift = 5;
        const int MantissaBits = 24;
        const int StateBits = 32;
        const float Span = 1.2F;
        const float Below = 0.1F;
        const float DarkSlope = 3;
        state ^= state << FirstShift;
        state ^= state >> SecondShift;
        state ^= state << ThirdShift;
        var encoded = ((state >> (StateBits - MantissaBits)) / (float)(1 << MantissaBits) * Span) - Below;
        return encoded < 0 ? encoded / DarkSlope : (float)IccSrgbTransfer.Decode(encoded);
    }
}
