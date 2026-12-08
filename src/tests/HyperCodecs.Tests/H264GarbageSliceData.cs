// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Makes slice data that is not a valid stream but is the same on every run, to reach the checks that damaged data trips.</summary>
internal static class H264GarbageSliceData
{
    /// <summary>The number of bytes of slice data.</summary>
    internal const int Length = 200;

    /// <summary>The number of patterns that seeds are spread over.</summary>
    private const int PatternCount = 7;

    /// <summary>The multiplier that spreads small seeds over the whole state.</summary>
    private const uint SeedSpread = 2_654_435_761;

    /// <summary>The first shift of the generator.</summary>
    private const int ShiftLeftFirst = 13;

    /// <summary>The second shift of the generator.</summary>
    private const int ShiftRight = 17;

    /// <summary>The third shift of the generator.</summary>
    private const int ShiftLeftSecond = 5;

    /// <summary>The pattern of all ones with a few changed bytes.</summary>
    private const int OnesWithNoise = 2;

    /// <summary>The pattern of all zeros with a changed byte.</summary>
    private const int ZerosWithNoise = 3;

    /// <summary>The pattern of all ones.</summary>
    private const int Ones = 0;

    /// <summary>The pattern of all zeros.</summary>
    private const int Zeros = 1;

    /// <summary>Makes the data for a seed.</summary>
    /// <param name="seed">The seed; seeds that differ by a multiple of seven share a pattern.</param>
    /// <returns>The data.</returns>
    internal static byte[] Make(int seed)
    {
        var state = ((uint)seed * SeedSpread) + 1;
        var data = new byte[Length];
        for (var index = 0; index < Length; index++)
        {
            state = Next(state);
            data[index] = (byte)state;
        }

        switch (seed % PatternCount)
        {
            case Ones:
                {
                    Array.Fill(data, byte.MaxValue);
                    break;
                }

            case Zeros:
                {
                    Array.Fill(data, (byte)0);
                    break;
                }

            case OnesWithNoise:
                {
                    var noise = data.AsSpan(0, Length).ToArray();
                    Array.Fill(data, byte.MaxValue);
                    data[noise[0] % Length] = noise[1];
                    data[noise[2] % Length] = noise[3];
                    break;
                }

            case ZerosWithNoise:
                {
                    var noise = data.AsSpan(0, Length).ToArray();
                    Array.Fill(data, (byte)0);
                    data[noise[0] % Length] = noise[1];
                    break;
                }

            default:
                {
                    break;
                }
        }

        return data;
    }

    /// <summary>Steps the generator.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The next state.</returns>
    private static uint Next(uint state)
    {
        state ^= state << ShiftLeftFirst;
        state ^= state >> ShiftRight;
        state ^= state << ShiftLeftSecond;
        return state;
    }
}
