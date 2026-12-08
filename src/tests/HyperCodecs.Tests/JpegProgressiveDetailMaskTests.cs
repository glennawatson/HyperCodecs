// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks the nonzero coefficient mask at every vector width the machine supports.</summary>
public sealed class JpegProgressiveDetailMaskTests
{
    /// <summary>The number of coefficients in a block.</summary>
    private const int BlockLength = 64;

    /// <summary>The spacing of nonzero coefficients in the alternating block.</summary>
    private const int Alternation = 2;

    /// <summary>The value written to a nonzero coefficient.</summary>
    private const short Marker = -3;

    /// <summary>Compares the mask with a scalar count for a single nonzero coefficient at every position and band end.</summary>
    /// <returns>A task that completes after every position is checked.</returns>
    [Test]
    public async Task Nonzero_SingleCoefficient_MatchesScalarMask()
    {
        var mismatches = 0;
        for (var position = 0; position < BlockLength; position++)
        {
            var block = new short[BlockLength];
            block[position] = Marker;
            mismatches += CountMismatches(block);
        }

        await Assert.That(mismatches).IsEqualTo(0);
    }

    /// <summary>Compares the mask with a scalar count for empty, full and alternating blocks.</summary>
    /// <returns>A task that completes after every block is checked.</returns>
    [Test]
    public async Task Nonzero_FullAndAlternatingBlocks_MatchesScalarMask()
    {
        var empty = new short[BlockLength];
        var full = new short[BlockLength];
        var alternating = new short[BlockLength];
        for (var index = 0; index < BlockLength; index++)
        {
            full[index] = Marker;
            alternating[index] = index % Alternation == 0 ? Marker : (short)0;
        }

        await Assert.That(CountMismatches(empty) + CountMismatches(full) + CountMismatches(alternating)).IsEqualTo(0);
    }

    /// <summary>Checks that the 512, 256 and 128-bit paths agree with the scalar mask on every single-coefficient block.</summary>
    /// <returns>A task that completes after every width is checked.</returns>
    [Test]
    public async Task Nonzero_EveryVectorWidth_MatchesScalarMask()
    {
        var mismatches = 0;
        for (var position = 0; position < BlockLength; position++)
        {
            var block = new short[BlockLength];
            block[position] = Marker;
            var expected = JpegProgressiveDetailMask.NonzeroScalar(block, BlockLength - 1);
            mismatches += JpegProgressiveDetailMask.NonzeroVector512(block) == expected ? 0 : 1;
            mismatches += JpegProgressiveDetailMask.NonzeroVector256(block) == expected ? 0 : 1;
            mismatches += JpegProgressiveDetailMask.NonzeroVector128(block) == expected ? 0 : 1;
            const ulong LowMask = 0xFF;
            mismatches += (JpegProgressiveDetailMask.NonzeroLowVector128(block) & LowMask) == (expected & LowMask) ? 0 : 1;
        }

        await Assert.That(mismatches).IsEqualTo(0);
    }

    /// <summary>Checks the width choice for every combination of hardware flags and band ends.</summary>
    /// <param name="vector128">Whether 128-bit vectors are accelerated.</param>
    /// <param name="vector256">Whether 256-bit vectors are accelerated.</param>
    /// <param name="vector512">Whether 512-bit vectors are accelerated.</param>
    /// <param name="last">The last coefficient of the band.</param>
    /// <param name="expected">The expected width.</param>
    /// <returns>A task that completes after the choice is checked.</returns>
    [Test]
    [Arguments(false, false, false, 0, (int)JpegMaskWidth.Scalar)]
    [Arguments(false, false, false, BlockLength - 1, (int)JpegMaskWidth.Scalar)]
    [Arguments(true, false, false, 0, (int)JpegMaskWidth.LowVector128)]
    [Arguments(true, false, false, BlockLength - 1, (int)JpegMaskWidth.Vector128)]
    [Arguments(true, true, false, 0, (int)JpegMaskWidth.LowVector128)]
    [Arguments(true, true, false, BlockLength - 1, (int)JpegMaskWidth.Vector256)]
    [Arguments(true, true, true, 0, (int)JpegMaskWidth.LowVector128)]
    [Arguments(true, true, true, BlockLength - 1, (int)JpegMaskWidth.Vector512)]
    [Arguments(false, false, true, BlockLength - 1, (int)JpegMaskWidth.Vector512)]
    [Arguments(false, true, false, BlockLength - 1, (int)JpegMaskWidth.Vector256)]
    public async Task ChooseWidth_HardwareFlags_PicksTheWidestPath(bool vector128, bool vector256, bool vector512, int last, int expected) =>
        await Assert.That((int)JpegProgressiveDetailMask.ChooseWidth(vector128, vector256, vector512, last)).IsEqualTo(expected);

    /// <summary>Checks that every width choice gives the scalar mask.</summary>
    /// <returns>A task that completes after every width is checked.</returns>
    [Test]
    public async Task Nonzero_EveryChosenWidth_MatchesScalarMask()
    {
        var block = new short[BlockLength];
        block[BlockLength - 1] = Marker;
        block[1] = Marker;
        var expected = JpegProgressiveDetailMask.NonzeroScalar(block, BlockLength - 1);
        foreach (var width in Enum.GetValues<JpegMaskWidth>())
        {
            var mask = JpegProgressiveDetailMask.Nonzero(block, BlockLength - 1, width);
            await Assert.That(width == JpegMaskWidth.LowVector128 ? mask & 0xFF : mask).IsEqualTo(width == JpegMaskWidth.LowVector128 ? expected & 0xFF : expected);
        }
    }

    /// <summary>Counts the band ends where the mask differs from the scalar mask inside the band.</summary>
    /// <param name="block">The coefficient block.</param>
    /// <returns>The number of differing band ends.</returns>
    private static int CountMismatches(short[] block)
    {
        var mismatches = 0;
        for (var last = 0; last < BlockLength; last++)
        {
            var expected = 0UL;
            for (var index = 0; index <= last; index++)
            {
                expected |= (block[index] != 0 ? 1UL : 0) << index;
            }

            var inBand = ulong.MaxValue >> (BlockLength - 1 - last);
            if ((JpegProgressiveDetailMask.Nonzero(block, last) & inBand) != expected)
            {
                mismatches++;
            }
        }

        return mismatches;
    }
}
