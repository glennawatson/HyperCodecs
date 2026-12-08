// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Round-trips random code-blocks of different shapes and densities through the block coder.</summary>
public sealed class Jpeg2000BlockRoundTripTests
{
    /// <summary>The space for an encoded block.</summary>
    private const int BufferLength = 1 << 16;

    /// <summary>The magnitude depth of the narrow blocks.</summary>
    private const int NarrowPlanes = 12;

    /// <summary>The magnitude depth of the wide blocks.</summary>
    private const int WidePlanes = 30;

    /// <summary>The number of random blocks of each shape.</summary>
    private const int Attempts = 6;

    /// <summary>The seed contribution of the width.</summary>
    private const int WidthSeed = 131;

    /// <summary>The seed contribution of the height.</summary>
    private const int HeightSeed = 17;

    /// <summary>The number of percentage points.</summary>
    private const int Percent = 100;

    /// <summary>The number of values of a sign choice.</summary>
    private const int Signs = 2;

    /// <summary>The negative width that makes the padded area zero.</summary>
    private const int ZeroAreaWidth = -2;

    /// <summary>Round-trips blocks through the narrow and wide decoders.</summary>
    /// <param name="width">The block width.</param>
    /// <param name="height">The block height.</param>
    /// <param name="density">The share of nonzero coefficients, in percent.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 1, 100)]
    [Arguments(3, 7, 50)]
    [Arguments(8, 8, 3)]
    [Arguments(8, 8, 95)]
    [Arguments(16, 5, 10)]
    [Arguments(32, 32, 1)]
    [Arguments(32, 32, 60)]
    [Arguments(64, 4, 20)]
    [Arguments(5, 64, 35)]
    public async Task WriteBand_RandomBlocks_DecodeExactly(int width, int height, int density, CancellationToken token)
    {
        var state = (uint)((width * WidthSeed) + (height * HeightSeed) + density);
        var matches = true;
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var count = width * height;
            var narrow = new int[count];
            var small = new short[count];
            var wide = new long[count];
            for (var index = 0; index < count; index++)
            {
                if (Jpeg2000TestNoise.Next(ref state, Percent) >= density)
                {
                    continue;
                }

                var depth = 1 + Jpeg2000TestNoise.Next(ref state, NarrowPlanes - 1);
                var value = Jpeg2000TestNoise.Next(ref state, 1 << depth) * (Jpeg2000TestNoise.Next(ref state, Signs) == 0 ? 1 : -1);
                narrow[index] = value;
                small[index] = (short)value;
                wide[index] = value * (long)(1 + Jpeg2000TestNoise.Next(ref state, (1 << (WidePlanes - NarrowPlanes)) - 1));
            }

            matches &= RoundTrip(small, width, height, token).AsSpan().SequenceEqual(narrow);
            matches &= RoundTrip(narrow, width, height, token).AsSpan().SequenceEqual(narrow);
            matches &= RoundTripWide(wide, width, height, token).AsSpan().SequenceEqual(wide);
        }

        await Assert.That(matches).IsTrue();
    }

    /// <summary>Rejects a block whose padded area is not positive.</summary>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteBand_NegativeWidth_Throws(CancellationToken token)
    {
        var band = new Jpeg2000TileBand(0, 0, ZeroAreaWidth, 1, Jpeg2000Tile.BandKind.Low, new(1, 0), default);

        await Assert.That(() => WriteBand(band, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => WriteCodewords(band, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Encodes a block and returns its decoded narrow coefficients.</summary>
    /// <typeparam name="T">The encoder's coefficient type.</typeparam>
    /// <param name="source">The coefficients.</param>
    /// <param name="width">The block width.</param>
    /// <param name="height">The block height.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>The decoded coefficients.</returns>
    private static int[] RoundTrip<T>(T[] source, int width, int height, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var band = new Jpeg2000TileBand(0, 0, width, height, Jpeg2000Tile.BandKind.Low, new(NarrowPlanes, 0), default);
        var encoded = new byte[BufferLength];
        var block = Jpeg2000EncodeBlock.WriteBand(source, width, band, encoded, token);
        var output = new int[width * height];
        if (block.Planes == 0)
        {
            return output;
        }

        var packet = new Jpeg2000Packet(0, block.Length, 1 + ((block.Planes - 1) * Jpeg2000CodingPasses.PassesPerPlane), block.Planes);
        Jpeg2000Block.Decode(encoded.AsSpan(1, block.Length), packet, band, output, width, token);
        return output;
    }

    /// <summary>Encodes a wide block and returns its decoded coefficients.</summary>
    /// <param name="source">The coefficients.</param>
    /// <param name="width">The block width.</param>
    /// <param name="height">The block height.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>The decoded coefficients.</returns>
    private static long[] RoundTripWide(long[] source, int width, int height, CancellationToken token)
    {
        var band = new Jpeg2000TileBand(0, 0, width, height, Jpeg2000Tile.BandKind.Diagonal, new(WidePlanes, 0), default);
        var encoded = new byte[BufferLength];
        var block = Jpeg2000EncodeBlock.WriteBand(source, width, band, encoded, token);
        var output = new long[width * height];
        if (block.Planes == 0)
        {
            return output;
        }

        var packet = new Jpeg2000Packet(0, block.Length, 1 + ((block.Planes - 1) * Jpeg2000CodingPasses.PassesPerPlane), block.Planes);
        var segments = new Jpeg2000BlockSegments(encoded.AsSpan(1, block.Length));
        Jpeg2000Block.DecodeWide(ref segments, packet, band, output, width, Jpeg2000BlockStyle.None, token);
        return output;
    }

    /// <summary>Calls the band writer with an invalid band.</summary>
    /// <param name="band">The band.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>The block length.</returns>
    private static int WriteBand(in Jpeg2000TileBand band, CancellationToken token) =>
        Jpeg2000EncodeBlock.WriteBand(new int[1], 1, band, new byte[BufferLength], token).Length;

    /// <summary>Calls the multi-segment writer with an invalid band.</summary>
    /// <param name="band">The band.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>The number of coded passes.</returns>
    private static int WriteCodewords(in Jpeg2000TileBand band, CancellationToken token) =>
        Jpeg2000EncodeCodewords.WriteCodewords(new int[1], 1, band, new byte[BufferLength], new int[1], new(Jpeg2000BlockStyle.None, false), token);
}
