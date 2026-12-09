// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes generated SOF9 scans with nonzero detail coefficients and restart markers.</summary>
public class HyperCodecsJpegArithmeticBenchmarks
{
    /// <summary>A small raster for which the fixed decode overhead is visible.</summary>
    private const int Thumbnail = 32;

    /// <summary>An odd size that exercises cropping around incomplete blocks.</summary>
    private const int OddSide = 257;

    /// <summary>A larger raster for measuring sustained entropy and transform work.</summary>
    private const int LargeSide = 1024;

    /// <summary>The constant quantisation step used in the generated frame.</summary>
    private const byte QuantisationStep = 24;

    /// <summary>The height field in the SOF9 header template.</summary>
    private const int HeightOffset = 5;

    /// <summary>The width field in the SOF9 header template.</summary>
    private const int WidthOffset = HeightOffset + sizeof(ushort);

    /// <summary>The codeword for a zero average coefficient, detail k=1 of +1, and EOB, from initial bins.</summary>
    private const byte DetailCodeword = 0x80;

    /// <summary>The number of bytes in a nonfinal unit and its trailing restart marker.</summary>
    private const int UnitBytes = 1 + sizeof(ushort);

    /// <summary>The largest restart marker sequence index.</summary>
    private const int RestartMask = 7;

    /// <summary>The generated SOF9 image bytes at the current size.</summary>
    private byte[] _encoded = [];

    /// <summary>The caller-owned output reused across invocations.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the generated raster width and height.</summary>
    [Params(Thumbnail, OddSide, LargeSide)]
    public int Side { get; set; }

    /// <summary>Builds one synthetic SOF9 image and allocates its reusable destination.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var size = new ImageSize(Side, Side);
        var writer = new ArrayBufferWriter<byte>();
        WriteHeaders(writer, size);
        AppendSyntheticUnits(writer, size.Width);
        _encoded = writer.WrittenSpan.ToArray();
        _pixels = new byte[size.RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes a whole image through the shared packed RGBA entry point.</summary>
    /// <returns>The first reconstructed sample.</returns>
    [Benchmark]
    public byte DecodeJpegArithmetic()
    {
        _ = ImageDecoders.Decode(_encoded, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Writes SOI, DQT, SOF9, DRI, and SOS for a sequential gray frame.</summary>
    /// <param name="writer">The synthetic JPEG destination.</param>
    /// <param name="size">The generated dimensions.</param>
    private static void WriteHeaders(ArrayBufferWriter<byte> writer, ImageSize size)
    {
        ReadOnlySpan<byte> prefix = [0xFF, 0xD8, 0xFF, 0xDB, 0x00, 0x43, 0x00];
        writer.Write(prefix);
        writer.GetSpan(JpegDiscreteCosineTransformOrder.Coefficients)[..JpegDiscreteCosineTransformOrder.Coefficients].Fill(QuantisationStep);
        writer.Advance(JpegDiscreteCosineTransformOrder.Coefficients);
        Span<byte> frame = [0xFF, 0xC9, 0x00, 0x0B, 0x08, 0x00, 0x00, 0x00, 0x00, 0x01, 0x01, 0x11, 0x00];
        BinaryPrimitives.WriteUInt16BigEndian(frame[HeightOffset..], (ushort)size.Height);
        BinaryPrimitives.WriteUInt16BigEndian(frame[WidthOffset..], (ushort)size.Width);
        writer.Write(frame);
        ReadOnlySpan<byte> scans = [0xFF, 0xDD, 0x00, 0x04, 0x00, 0x01, 0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00];
        writer.Write(scans);
    }

    /// <summary>Repeats the same independently initialized nonzero detail block in every coded unit.</summary>
    /// <param name="writer">The output immediately after SOS.</param>
    /// <param name="width">The width of the square raster.</param>
    private static void AppendSyntheticUnits(ArrayBufferWriter<byte> writer, int width)
    {
        var columns = (width + JpegDiscreteCosineTransformOrder.Side - 1) / JpegDiscreteCosineTransformOrder.Side;
        var units = columns * columns;
        var length = units * UnitBytes;
        var target = writer.GetSpan(length);
        for (var unit = 0; unit < units - 1; unit++)
        {
            var offset = unit * UnitBytes;
            target[offset] = DetailCodeword;
            target[offset + 1] = byte.MaxValue;
            target[offset + UnitBytes - 1] = (byte)(JpegMarker.DefineRestart0 + (unit & RestartMask));
        }

        target[length - UnitBytes] = DetailCodeword;
        target[length - sizeof(ushort)] = byte.MaxValue;
        target[length - 1] = (byte)JpegMarker.EndOfImage;
        writer.Advance(length);
    }
}
