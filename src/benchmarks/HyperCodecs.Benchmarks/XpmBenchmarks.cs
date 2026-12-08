// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures XPM decoding with solid and mixed-color rows.</summary>
public class XpmBenchmarks
{
    /// <summary>The number of pixels in each row.</summary>
    private const int Width = 256;

    /// <summary>The number of image rows.</summary>
    private const int Height = 192;

    /// <summary>The distance between two occurrences of the alternating symbol.</summary>
    private const int SymbolStep = 2;

    /// <summary>The reusable destination for packed RGBA pixels.</summary>
    private readonly byte[] _pixels = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];

    /// <summary>The XPM2 input with a single color per row.</summary>
    private byte[] _solid = [];

    /// <summary>The XPM2 input with nonuniform rows.</summary>
    private byte[] _mixed = [];

    /// <summary>Builds both XPM2 sources outside the measured work.</summary>
    [GlobalSetup]
    public void Setup()
    {
        Span<byte> row = stackalloc byte[Width + 1];
        row[..Width].Fill((byte)'a');
        row[^1] = (byte)'\n';
        _solid = BuildImage(row);
        for (var index = 1; index < Width; index += SymbolStep)
        {
            row[index] = (byte)'b';
        }

        _mixed = BuildImage(row);
    }

    /// <summary>Decodes repeated symbols using the solid-row path.</summary>
    /// <returns>The first output channel.</returns>
    [Benchmark]
    public byte DecodeSolidXpm()
    {
        _ = ImageDecoders.Decode(_solid, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes alternating symbols using the general table lookup path.</summary>
    /// <returns>The first output channel.</returns>
    [Benchmark]
    public byte DecodeMixedXpm()
    {
        _ = ImageDecoders.Decode(_mixed, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Builds the plain XPM2 input with one supplied row repeated.</summary>
    /// <param name="row">An encoded row containing one symbol per pixel and a line feed.</param>
    /// <returns>The encoded XPM2 image.</returns>
    private static byte[] BuildImage(ReadOnlySpan<byte> row)
    {
        var header = "! XPM2\n256 192 2 1\na c #304050\nb c #A0B0C0\n"u8;
        var image = new byte[header.Length + (row.Length * Height)];
        header.CopyTo(image);
        var raster = image.AsSpan(header.Length);
        for (var offset = 0; offset < raster.Length; offset += row.Length)
        {
            row.CopyTo(raster[offset..]);
        }

        return image;
    }
}
