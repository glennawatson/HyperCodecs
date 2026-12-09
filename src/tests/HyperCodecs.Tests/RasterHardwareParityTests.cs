// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using HyperCodecs.Images.Avif;
using HyperCodecs.Images.Dds;
using HyperCodecs.Images.SunRaster;

namespace HyperCodecs.Tests;

/// <summary>Checks that scalar and vector paths of the raster helpers give identical output.</summary>
public sealed class RasterHardwareParityTests
{
    /// <summary>The seed of the generated data.</summary>
    private const int Seed = 29;

    /// <summary>The multiplier that scrambles the generated indices.</summary>
    private const int Stride = 5;

    /// <summary>The number of random blocks decoded per format.</summary>
    private const int BlockRounds = 64;

    /// <summary>The visible height of the luma test raster.</summary>
    private const int LumaHeight = 3;

    /// <summary>Gets every block format that has a block to decode.</summary>
    /// <returns>The format values.</returns>
    public static IEnumerable<Func<int>> BlockFormats() =>
        Enum.GetValues<DdsBlockFormat>().Where(static format => format != DdsBlockFormat.None).Select(static format => (Func<int>)(() => (int)format));

    /// <summary>Decodes random blocks of every format with and without vector shuffles.</summary>
    /// <param name="format">The block format.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [MethodDataSource(nameof(BlockFormats))]
    public async Task DecodeBlock_ShuffleAndScalarMatch(int format)
    {
        var block = new byte[DdsBlockDecoder.GetBlockLength((DdsBlockFormat)format)];
        var random = new SeededRandom(Seed + format);
        for (var round = 0; round < BlockRounds; round++)
        {
            random.NextBytes(block);
            var scalar = new byte[DdsBlockDecoder.RowBytes * DdsBlockDecoder.Edge];
            var vector = new byte[scalar.Length];
            DdsBlockDecoder.Decode(block, scalar, DdsBlockDecoder.RowBytes, (DdsBlockFormat)format, shuffle: false);
            DdsBlockDecoder.Decode(block, vector, DdsBlockDecoder.RowBytes, (DdsBlockFormat)format, Vector128.IsHardwareAccelerated);
            await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
        }
    }

    /// <summary>Expands two- and eight-colour rows with and without vectors.</summary>
    /// <param name="colors">The number of palette colours.</param>
    /// <param name="width">The row width.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(2, 3)]
    [Arguments(2, 37)]
    [Arguments(8, 5)]
    [Arguments(8, 41)]
    public async Task Write_Palette_VectorAndScalarMatch(int colors, int width)
    {
        var palette = new uint[colors];
        for (var index = 0; index < colors; index++)
        {
            palette[index] = 0xFF000000U | (uint)(index * 0x010305);
        }

        var indices = new byte[width];
        for (var index = 0; index < width; index++)
        {
            indices[index] = (byte)(((index * Stride) + (index >> 1)) % colors);
        }

        var scalar = new uint[width];
        var vector = new uint[width];
        Av1PalettePixels.Write(indices, palette, scalar, vector128: false, avx2: false);
        Av1PalettePixels.Write(indices, palette, vector, Vector128.IsHardwareAccelerated, Avx2.IsSupported);
        await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
    }

    /// <summary>Expands luma rows with and without byte shuffles.</summary>
    /// <param name="width">The visible width.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(7)]
    [Arguments(16)]
    [Arguments(35)]
    public async Task WriteLuma_VectorAndScalarMatch(int width, CancellationToken token)
    {
        var map = new byte[width * LumaHeight];
        new SeededRandom(Seed).NextBytes(map);
        for (var index = 0; index < map.Length; index++)
        {
            map[index] &= 0x03;
        }

        byte[] palette = [0x10, 0x40, 0x90, 0xE0];
        Av1RasterTarget target = new(new(width, LumaHeight), new(width, LumaHeight), width);
        var scalar = new byte[map.Length];
        var vector = new byte[map.Length];
        Av1PalettePixels.WriteLuma(map, width, target, palette, scalar, vector128: false, token);
        Av1PalettePixels.WriteLuma(map, width, target, palette, vector, Vector128.IsHardwareAccelerated, token);
        await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
    }

    /// <summary>Resolves unused palette indices with and without a parallel bit deposit.</summary>
    /// <param name="symbol">The symbol past the promoted indices.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task Decode_UnusedIndex_DepositAndScalarMatch(int symbol)
    {
        var order = new Av1PaletteOrder(0x02, 0b101, 0x02, 0);
        await Assert.That(order.Decode(symbol, Bmi2.IsSupported)).IsEqualTo(order.Decode(symbol, deposit: false));
    }

    /// <summary>Converts true colour rows with and without vectors.</summary>
    /// <param name="pixelBytes">The stored bytes per pixel.</param>
    /// <param name="redFirst">Whether the first colour byte is red.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(3, true)]
    [Arguments(3, false)]
    [Arguments(4, true)]
    [Arguments(4, false)]
    public async Task ConvertTrueColor_VectorAndScalarMatch(int pixelBytes, bool redFirst)
    {
        const int Pixels = 23;
        var source = new byte[(Pixels * pixelBytes) + pixelBytes];
        new SeededRandom(Seed).NextBytes(source);
        var scalar = new uint[Pixels];
        var vector = new uint[Pixels];
        SunRasterPixels.ConvertTrueColor(source, scalar, pixelBytes, redFirst, vectorize: false);
        SunRasterPixels.ConvertTrueColor(source, vector, pixelBytes, redFirst, Vector128.IsHardwareAccelerated);
        await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
    }
}
