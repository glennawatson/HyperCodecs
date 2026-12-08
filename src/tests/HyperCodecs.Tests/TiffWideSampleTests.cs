// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;
using static HyperCodecs.Tests.TiffTestPage;

namespace HyperCodecs.Tests;

/// <summary>Checks that 16-bit and 32-bit pages decode to the same pixels in either byte order, with and without prediction.</summary>
public sealed class TiffWideSampleTests
{
    /// <summary>The number of bits in a byte.</summary>
    private const uint BitsPerByte = 8;

    /// <summary>The number of pixels across the narrow pages.</summary>
    private const int NarrowWidth = 2;

    /// <summary>The number of pixels across the wide pages, enough to fill a vector of samples.</summary>
    private const int WideWidth = 64;

    /// <summary>The bit depth of a short sample.</summary>
    private const uint ShortBits = 16;

    /// <summary>The bit depth of a long sample.</summary>
    private const uint LongBits = 32;

    /// <summary>The SampleFormat value of signed integers.</summary>
    private const uint Signed = 2;

    /// <summary>The SampleFormat value of floating point numbers.</summary>
    private const uint Floating = 3;

    /// <summary>The Predictor value of horizontal differencing.</summary>
    private const uint Differencing = 2;

    /// <summary>The number of samples of a red, green, blue page.</summary>
    private const int ThreeSamples = 3;

    /// <summary>A sample value that uses every byte.</summary>
    private const uint Mixed = 0x1234_5678;

    /// <summary>A second sample value that uses every byte.</summary>
    private const uint Other = 0xF0E0_D0C0;

    /// <summary>The bit pattern of a quarter as a single-precision number.</summary>
    private const uint FloatQuarter = 0x3E80_0000;

    /// <summary>The bit pattern of a quiet not-a-number.</summary>
    private const uint FloatNotANumber = 0x7FC0_0000;

    /// <summary>Checks that gray pages of every depth, format and prediction decode identically in both byte orders.</summary>
    /// <param name="bits">The bit depth.</param>
    /// <param name="format">The SampleFormat value.</param>
    /// <param name="predictor">The Predictor value.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ShortBits, 1U, 1U, NarrowWidth)]
    [Arguments(ShortBits, 1U, Differencing, NarrowWidth)]
    [Arguments(ShortBits, Signed, 1U, NarrowWidth)]
    [Arguments(ShortBits, 1U, 1U, WideWidth)]
    [Arguments(ShortBits, 1U, Differencing, WideWidth)]
    [Arguments(LongBits, 1U, 1U, NarrowWidth)]
    [Arguments(LongBits, 1U, Differencing, NarrowWidth)]
    [Arguments(LongBits, Signed, 1U, NarrowWidth)]
    [Arguments(LongBits, Floating, 1U, NarrowWidth)]
    public async Task Decode_GrayPage_IsTheSameInBothByteOrders(uint bits, uint format, uint predictor, int width, CancellationToken cancellationToken)
    {
        var values = Enumerable.Range(0, width).Select(static index => (index & 1) == 0 ? Mixed : Other).ToArray();
        if (format == Floating)
        {
            values = [FloatQuarter, FloatNotANumber];
        }

        var page = new WidePage(bits, format, predictor, 1, width);
        var little = Decode(true, page, values, cancellationToken);
        var big = Decode(false, page, values, cancellationToken);
        await Assert.That(big).IsEquivalentTo(little);
        await Assert.That(Array.Exists(little, static value => value != 0)).IsTrue();
    }

    /// <summary>Checks that red, green, blue pages decode identically in both byte orders, with and without prediction.</summary>
    /// <param name="bits">The bit depth.</param>
    /// <param name="predictor">The Predictor value.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ShortBits, 1U, NarrowWidth)]
    [Arguments(ShortBits, Differencing, NarrowWidth)]
    [Arguments(ShortBits, Differencing, WideWidth)]
    [Arguments(LongBits, 1U, NarrowWidth)]
    [Arguments(LongBits, Differencing, NarrowWidth)]
    public async Task Decode_RedGreenBluePage_IsTheSameInBothByteOrders(uint bits, uint predictor, int width, CancellationToken cancellationToken)
    {
        var values = Enumerable.Range(0, width * ThreeSamples).Select(static index => (index & 1) == 0 ? Mixed : Other).ToArray();
        var page = new WidePage(bits, 1, predictor, ThreeSamples, width);
        var little = Decode(true, page, values, cancellationToken);
        var big = Decode(false, page, values, cancellationToken);
        await Assert.That(big).IsEquivalentTo(little);
        await Assert.That(Array.Exists(little, static value => value != 0)).IsTrue();
    }

    /// <summary>Decodes a page whose samples are the given values in the given byte order.</summary>
    /// <param name="littleEndian">Whether the file is little-endian.</param>
    /// <param name="page">The shape of the page.</param>
    /// <param name="values">The sample values, truncated to the bit depth.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded pixels.</returns>
    private static byte[] Decode(bool littleEndian, WidePage page, uint[] values, CancellationToken cancellationToken)
    {
        var (bits, format, predictor, samples, width) = page;
        var sampleBytes = (int)(bits / BitsPerByte);
        var strip = new byte[values.Length * sampleBytes];
        for (var index = 0; index < values.Length; index++)
        {
            Write(strip.AsSpan(index * sampleBytes), littleEndian, bits, values[index]);
        }

        var bitsPerSample = new ulong[samples];
        Array.Fill(bitsPerSample, bits);
        var formats = new ulong[samples];
        Array.Fill(formats, format);
        var file = Make(
            littleEndian,
            entries =>
            {
                entries[ImageWidth] = TiffTestEntry.Long(ImageWidth, (ulong)width);
                entries[StripByteCounts] = TiffTestEntry.Long(StripByteCounts, (ulong)strip.Length);
                entries[BitsPerSample] = TiffTestEntry.Short(BitsPerSample, bitsPerSample);
                entries[SamplesPerPixel] = TiffTestEntry.Short(SamplesPerPixel, (ulong)samples);
                entries[SampleFormat] = TiffTestEntry.Short(SampleFormat, formats);
                entries[Predictor] = TiffTestEntry.Short(Predictor, predictor);
                entries[Photometric] = TiffTestEntry.Short(Photometric, samples == 1 ? BlackIsZero : RedGreenBlue);
            },
            strip);
        var output = new byte[width * sizeof(uint)];
        _ = TiffImages.Decode(file, 0, output, cancellationToken);
        return [.. output, .. Native(file, TiffRasterConversion.Nearest, cancellationToken), .. Native(file, TiffRasterConversion.Truncate, cancellationToken)];
    }

    /// <summary>Decodes a page to its native raster format.</summary>
    /// <param name="file">The TIFF file.</param>
    /// <param name="conversion">How samples are narrowed to bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The native rows.</returns>
    private static byte[] Native(byte[] file, TiffRasterConversion conversion, CancellationToken cancellationToken)
    {
        var raster = TiffImages.OpenRaster(file, 0, conversion, cancellationToken);
        var rows = new byte[raster.ByteCount];
        raster.Decode(rows, cancellationToken);
        return rows;
    }

    /// <summary>Writes one sample in the given byte order.</summary>
    /// <param name="target">The bytes of the sample.</param>
    /// <param name="littleEndian">Whether to write little-endian.</param>
    /// <param name="bits">The bit depth.</param>
    /// <param name="value">The value.</param>
    private static void Write(Span<byte> target, bool littleEndian, uint bits, uint value)
    {
        if (bits == ShortBits)
        {
            var word = (ushort)value;
            if (littleEndian)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(target, word);
            }
            else
            {
                BinaryPrimitives.WriteUInt16BigEndian(target, word);
            }

            return;
        }

        if (littleEndian)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(target, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32BigEndian(target, value);
        }
    }

    /// <summary>The shape of a page of wide samples.</summary>
    /// <param name="Bits">The bit depth.</param>
    /// <param name="Format">The SampleFormat value.</param>
    /// <param name="Predictor">The Predictor value.</param>
    /// <param name="Samples">The number of samples per pixel.</param>
    /// <param name="Width">The width in pixels.</param>
    private readonly record struct WidePage(uint Bits, uint Format, uint Predictor, int Samples, int Width);
}
