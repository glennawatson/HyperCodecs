// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Xpm;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures XPM encoding for solid, icon-sized and large palettes.</summary>
public class XpmEncoderBenchmarks
{
    /// <summary>The input raster columns.</summary>
    private const int Width = 257;

    /// <summary>The input raster rows.</summary>
    private const int Height = 129;

    /// <summary>The number of colours in the solid case.</summary>
    private const int Solid = 1;

    /// <summary>The number of colours in the one-character symbol case.</summary>
    private const int IconColors = 16;

    /// <summary>The number of colours in the three-character symbol case.</summary>
    private const int ManyColors = 4097;

    /// <summary>The packed alpha channel of an opaque sample.</summary>
    private const uint Opaque = 0xFF000000;

    /// <summary>The dimensions shared by all benchmark cases.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The reused destination writer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The reused source raster.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>Gets or sets the number of distinct input colours.</summary>
    [Params(Solid, IconColors, ManyColors)]
    public int Colors { get; set; }

    /// <summary>Fills the raster and reserves the output buffer outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        for (var index = 0; index < Width * Height; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(_pixels.AsSpan(index * ImageSize.PixelBytes), Opaque | (uint)(index % Colors));
        }

        XpmEncoder.Encode(_pixels, Size, _writer, CancellationToken.None);
    }

    /// <summary>Writes the input raster as a C-array XPM image.</summary>
    /// <returns>The number of output bytes.</returns>
    [Benchmark]
    public int EncodeXpm()
    {
        _writer.ResetWrittenCount();
        XpmEncoder.Encode(_pixels, Size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
