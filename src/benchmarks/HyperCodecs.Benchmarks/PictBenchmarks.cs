// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Pict;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures QuickDraw vector rasterization and planar PackBits decoding.</summary>
public class PictBenchmarks
{
    /// <summary>The width of the vector picture.</summary>
    private const int Width = 256;

    /// <summary>The height of the vector picture.</summary>
    private const int Height = 256;

    /// <summary>The width of the component PackBits picture.</summary>
    private const int BitmapWidth = 128;

    /// <summary>The height of the component PackBits picture.</summary>
    private const int BitmapHeight = 128;

    /// <summary>The raster dimensions for the vector workload.</summary>
    private static readonly ImageSize VectorSize = new(Width, Height);

    /// <summary>The raster dimensions for the PackBits workload.</summary>
    private static readonly ImageSize BitmapSize = new(BitmapWidth, BitmapHeight);

    /// <summary>The caller-owned RGBA output, shared across runs.</summary>
    private readonly byte[] _redGreenBlueAlpha = new byte[VectorSize.RedGreenBlueAlphaByteCount];

    /// <summary>PICT 1 with a red rectangle and blue oval.</summary>
    private readonly byte[] _vector = Convert.FromHexString(
        "0000000000000100010011010E000000CD310010001000F000F00E00000199510030003000D000D0FF");

    /// <summary>PICT 2 with length-prefixed PackBits rows.</summary>
    private byte[] _bitmap = [];

    /// <summary>Builds a 128-row PICT with distinct runs for each RGB plane.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var header = Convert.FromHexString(
            "00000000000000800080001102FF0C00FFFE00000048000000480000000000000080008000000000"
            + "009A000000FF82000000000000800080000000040000000000480000004800000010002000030008000000000000000000000000"
            + "000000000080008000000000008000800040");
        var row = Convert.FromHexString("0006815581AA81FF");
        var end = Convert.FromHexString("00FF");
        _bitmap = new byte[header.Length + (BitmapHeight * row.Length) + end.Length];
        header.CopyTo(_bitmap.AsSpan());
        for (var y = 0; y < BitmapHeight; y++)
        {
            row.CopyTo(_bitmap.AsSpan(header.Length + (y * row.Length)));
        }

        end.CopyTo(_bitmap.AsSpan(^end.Length));
    }

    /// <summary>Renders an oval overlapping a rectangle into a caller-owned buffer.</summary>
    /// <returns>The final color at the middle of the picture.</returns>
    [Benchmark]
    public byte RenderShapes()
    {
        _ = PictImage.Decode(_vector, _redGreenBlueAlpha, CancellationToken.None);
        return _redGreenBlueAlpha[((Height / sizeof(ushort)) * Width * ImageSize.PixelBytes) + 1];
    }

    /// <summary>Expands component PackBits runs into a caller-owned buffer.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodePlanarPackBits()
    {
        _ = PictImage.Decode(_bitmap, _redGreenBlueAlpha.AsSpan(0, BitmapSize.RedGreenBlueAlphaByteCount), CancellationToken.None);
        return _redGreenBlueAlpha[0];
    }
}
