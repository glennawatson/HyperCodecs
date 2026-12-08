// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures direct RGBA output of TIFF Compression 7 strips.</summary>
public class HyperCodecsTiffJpegBenchmarks
{
    /// <summary>The edge of the smaller JPEG strip.</summary>
    private const int SmallEdge = 32;

    /// <summary>The edge of the larger JPEG strip.</summary>
    private const int LargeEdge = 512;

    /// <summary>The TIFF ImageWidth entry's inline value position.</summary>
    private const int WidthSlot = 18;

    /// <summary>The TIFF ImageLength entry's inline value position.</summary>
    private const int HeightSlot = 30;

    /// <summary>The TIFF RowsPerStrip entry's inline value position.</summary>
    private const int RowsSlot = 102;

    /// <summary>The TIFF StripByteCounts entry's inline value position.</summary>
    private const int StripLengthSlot = 114;

    /// <summary>The synthetic TIFF input.</summary>
    private byte[] _source = [];

    /// <summary>The reusable packed output.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the width and height of the synthetic page.</summary>
    [Params(SmallEdge, LargeEdge)]
    public int Edge { get; set; }

    /// <summary>Generates representative nonconstant input and encodes its TIFF/JPEG strip.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var size = new ImageSize(Edge, Edge);
        _pixels = new byte[size.RedGreenBlueAlphaByteCount];
        SetPixels(_pixels, size);
        var encoded = new ArrayBufferWriter<byte>();
        JpegEncoder.Encode(_pixels, size, encoded, CancellationToken.None);
        _source = Wrap(encoded.WrittenSpan, Edge);
    }

    /// <summary>Decodes the JPEG strip to the reused TIFF output buffer.</summary>
    /// <returns>The decoded page size.</returns>
    [Benchmark]
    public ImageSize DecodeJpegStrip() => TiffImages.Decode(_source, 0, _pixels, CancellationToken.None);

    /// <summary>Sets an RGB gradient with distinct values in each component.</summary>
    /// <param name="pixels">The packed RGBA input.</param>
    /// <param name="size">The image dimensions.</param>
    private static void SetPixels(Span<byte> pixels, ImageSize size)
    {
        const int Blue = 2;
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var pixel = pixels.Slice(((y * size.Width) + x) * ImageSize.PixelBytes, ImageSize.PixelBytes);
                pixel[0] = (byte)x;
                pixel[1] = (byte)y;
                pixel[Blue] = (byte)(x ^ y);
                pixel[^1] = byte.MaxValue;
            }
        }
    }

    /// <summary>Wraps an interchange JPEG in a single-strip TIFF with a full-range YCbCr declaration.</summary>
    /// <param name="jpeg">The encoded JPEG strip.</param>
    /// <param name="edge">The square image dimension.</param>
    /// <returns>The TIFF file.</returns>
    private static byte[] Wrap(ReadOnlySpan<byte> jpeg, int edge)
    {
        var header = Convert.FromHexString(
            "49492A00080000000B00"
            + "000104000100000000000000"
            + "010104000100000000000000"
            + "020103000300000092000000"
            + "030103000100000007000000"
            + "060103000100000006000000"
            + "1101040001000000C8000000"
            + "150103000100000003000000"
            + "160104000100000000000000"
            + "170104000100000000000000"
            + "120203000200000001000100"
            + "140205000600000098000000"
            + "00000000080008000800"
            + "0000000001000000FF00000001000000"
            + "8000000001000000FF00000001000000"
            + "8000000001000000FF00000001000000");
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(WidthSlot), (uint)edge);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(HeightSlot), (uint)edge);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(RowsSlot), (uint)edge);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(StripLengthSlot), (uint)jpeg.Length);
        var source = new byte[header.Length + jpeg.Length];
        header.AsSpan().CopyTo(source);
        jpeg.CopyTo(source.AsSpan(header.Length));
        return source;
    }
}
