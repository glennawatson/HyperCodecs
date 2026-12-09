// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Fits;

namespace HyperCodecs.Tests;

/// <summary>Checks FITS argument validation, preview windows and sample storage helpers.</summary>
public sealed class FitsEdgeTests
{
    /// <summary>A BLANK marker that does not fit a byte.</summary>
    private const int OutsideByte = 300;

    /// <summary>The number of pixels in a row that fills whole vectors.</summary>
    private const int WideRow = 8;

    /// <summary>The number of samples written by the fill test.</summary>
    private const int Samples = 3;

    /// <summary>The byte width of a double.</summary>
    private const int DoubleBytes = sizeof(double);

    /// <summary>The calibration with every card.</summary>
    private static readonly FitsScaling Calibrated = new(2, 1.5, short.MinValue);

    /// <summary>The dimensions of the float images.</summary>
    private static readonly int[] TwoByTwo = [2, 2];

    /// <summary>The dimensions of two samples.</summary>
    private static readonly int[] TwoSamples = [2];

    /// <summary>The float images that have no finite value, one value and a range of values.</summary>
    private static readonly float[][] FloatImages = [[float.NaN, float.NaN, float.NaN, float.NaN], [5F, 5F, 5F, 5F], [1F, 2F, 3F, 4F]];

    /// <summary>Rejects preview windows whose ends are not finite.</summary>
    /// <param name="black">The black point.</param>
    /// <param name="white">The white point.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(double.NaN, 1.0)]
    [Arguments(0.0, double.PositiveInfinity)]
    [Arguments(1.0, 1.0)]
    public async Task Decode_InvalidWindow_Throws(double black, double white, CancellationToken cancellationToken)
    {
        var source = FitsTestFiles.ByteImage();
        var pixels = new byte[sizeof(int) * sizeof(int)];
        await Assert.That(() => FitsImages.Decode(source, pixels, new(0, 0), new(black, white), cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Renders float images with no finite value, a constant value and a spread of values.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FloatImages_RenderWithAndWithoutRange(CancellationToken cancellationToken)
    {
        var pixels = new byte[sizeof(int) * sizeof(int)];
        foreach (var samples in FloatImages)
        {
            var file = new ArrayBufferWriter<byte>();
            FitsImages.EncodeSamples(samples, TwoByTwo, FitsScaling.Identity, file, cancellationToken);
            _ = FitsImages.Decode(file.WrittenSpan, pixels, cancellationToken);
        }

        await Assert.That(pixels[0]).IsEqualTo((byte)0);
        await Assert.That(pixels[(sizeof(int) * 0x03) + 0x03]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects calibration that cannot be written.</summary>
    /// <param name="scale">The BSCALE value.</param>
    /// <param name="zero">The BZERO value.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(double.NaN, 0.0)]
    [Arguments(1.0, double.PositiveInfinity)]
    public async Task EncodeSamples_NonFiniteScaling_Throws(double scale, double zero, CancellationToken cancellationToken)
    {
        var file = new ArrayBufferWriter<byte>();
        await Assert.That(() => FitsImages.EncodeSamples<short>([1], [1], new(scale, zero, null), file, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects a BLANK value that does not fit the stored type.</summary>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeSamples_BlankOutsideType_Throws(CancellationToken cancellationToken)
    {
        var file = new ArrayBufferWriter<byte>();
        await Assert.That(() => FitsImages.EncodeSamples<byte>([1], [1], new(1, 0, OutsideByte), file, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Writes a BLANK card and reads it back.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeSamples_Blank_RoundTrips(CancellationToken cancellationToken)
    {
        var file = new ArrayBufferWriter<byte>();
        FitsImages.EncodeSamples<short>([1, short.MinValue], TwoSamples, Calibrated, file, cancellationToken);
        var information = FitsImages.GetInformation(file.WrittenSpan, cancellationToken);
        await Assert.That(information.Scaling).IsEqualTo(Calibrated);
    }

    /// <summary>Appends a tiled image extension after a primary image.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeTiledImageExtension_AfterPrimary_ReadsBack(CancellationToken cancellationToken)
    {
        var file = new ArrayBufferWriter<byte>();
        FitsImages.EncodeSamples<byte>([], [], FitsScaling.Identity, file, cancellationToken);
        FitsImages.EncodeTiledImageExtension<short>([0x01, 0x02, 0x03, 0x04], [0x02, 0x02], FitsScaling.Identity, FitsTileCompression.Rice, file, cancellationToken);
        var samples = new short[4];
        _ = FitsImages.ReadRaw(file.WrittenSpan, samples, new(1, 0), cancellationToken);
        await Assert.That(MemoryExtensions.SequenceEqual<short>(samples, [0x01, 0x02, 0x03, 0x04])).IsTrue();
    }

    /// <summary>Rejects grayscale input with a coloured pixel in a whole vector.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_ColourInWideRow_Throws(CancellationToken cancellationToken)
    {
        var pixels = new byte[WideRow * sizeof(int)];
        for (var index = 0; index < pixels.Length; index += sizeof(int))
        {
            pixels[index] = 0x40;
            pixels[index + 1] = 0x40;
            pixels[index + 0x02] = 0x40;
            pixels[index + 0x03] = byte.MaxValue;
        }

        pixels[sizeof(int)] = 0x41;
        var file = new ArrayBufferWriter<byte>();
        await Assert.That(() => FitsImages.Encode(pixels, new(WideRow, 1), file, cancellationToken)).Throws<ArgumentException>();
    }

    /// <summary>Rejects a selection beyond the last header data unit.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetInformation_SelectionPastTheEnd_Throws(CancellationToken cancellationToken)
    {
        var source = FitsTestFiles.ByteImage();
        await Assert.That(() => FitsImages.GetInformation(source, new(1, 0), cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Round trips integer masks of every width through PLIO.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeTiledSamples_PlioEveryWidth_RoundTrips(CancellationToken cancellationToken)
    {
        await Assert.That(PlioRoundTrip<byte>(cancellationToken)).IsTrue();
        await Assert.That(PlioRoundTrip<short>(cancellationToken)).IsTrue();
        await Assert.That(PlioRoundTrip<int>(cancellationToken)).IsTrue();
        await Assert.That(PlioRoundTrip<long>(cancellationToken)).IsTrue();
    }

    /// <summary>Checks the BITPIX table.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_AllBitsPerPixel_MapsOrRejects()
    {
        long[] known = [8, 16, 32, 64, -32, -64];
        foreach (var bits in known)
        {
            await Assert.That((long)FitsSampleStorage.Parse(bits)).IsEqualTo(bits);
        }

        await Assert.That(static () => FitsSampleStorage.Parse(0x07)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the sample type of each managed type.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Of_ManagedTypes_MapsOrRejects()
    {
        await Assert.That(FitsSampleStorage.Of<byte>()).IsEqualTo(FitsSampleType.UnsignedByte);
        await Assert.That(FitsSampleStorage.Of<short>()).IsEqualTo(FitsSampleType.Int16);
        await Assert.That(FitsSampleStorage.Of<int>()).IsEqualTo(FitsSampleType.Int32);
        await Assert.That(FitsSampleStorage.Of<long>()).IsEqualTo(FitsSampleType.Int64);
        await Assert.That(FitsSampleStorage.Of<float>()).IsEqualTo(FitsSampleType.Single);
        await Assert.That(FitsSampleStorage.Of<double>()).IsEqualTo(FitsSampleType.Double);
        await Assert.That(static () => FitsSampleStorage.Of<uint>()).Throws<NotSupportedException>();
    }

    /// <summary>Checks which BLANK values fit each type.</summary>
    /// <param name="type">The stored type.</param>
    /// <param name="blank">The marker.</param>
    /// <param name="expected">Whether it fits.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FitsSampleType.UnsignedByte, 255L, true)]
    [Arguments(FitsSampleType.UnsignedByte, 256L, false)]
    [Arguments(FitsSampleType.UnsignedByte, -1L, false)]
    [Arguments(FitsSampleType.Int16, 32_767L, true)]
    [Arguments(FitsSampleType.Int16, 32_768L, false)]
    [Arguments(FitsSampleType.Int16, -32_769L, false)]
    [Arguments(FitsSampleType.Int32, 2_147_483_647L, true)]
    [Arguments(FitsSampleType.Int32, 2_147_483_648L, false)]
    [Arguments(FitsSampleType.Int32, -2_147_483_649L, false)]
    [Arguments(FitsSampleType.Int64, long.MaxValue, true)]
    [Arguments(FitsSampleType.Single, 0L, false)]
    [Arguments(FitsSampleType.Double, 0L, false)]
    public async Task AllowsBlank_ByType_MatchesRange(FitsSampleType type, long blank, bool expected) =>
        await Assert.That(FitsSampleStorage.AllowsBlank(type, blank)).IsEqualTo(expected);

    /// <summary>Fills every width with and without byte swapping.</summary>
    /// <param name="width">The sample width.</param>
    /// <param name="swap">Whether to swap.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, false)]
    [Arguments(2, false)]
    [Arguments(2, true)]
    [Arguments(4, false)]
    [Arguments(4, true)]
    [Arguments(DoubleBytes, false)]
    [Arguments(DoubleBytes, true)]
    public async Task Fill_AllWidths_RepeatsTheSample(int width, bool swap)
    {
        var destination = new byte[width * Samples];
        FitsSampleStorage.Fill(destination, width, 0x01020304U, swap);
        var expected = new byte[width];
        var native = BitConverter.GetBytes((ulong)0x01020304U)[..width];
        native.CopyTo(expected, 0);
        if (swap)
        {
            Array.Reverse(expected);
        }

        for (var sample = 0; sample < Samples; sample++)
        {
            await Assert.That(destination.AsSpan(sample * width, width).SequenceEqual(expected)).IsTrue();
        }
    }

    /// <summary>Copies every width and checks the byte order is reversed.</summary>
    /// <param name="width">The sample width.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(4)]
    [Arguments(DoubleBytes)]
    public async Task Copy_AllWidths_ReversesEachSample(int width)
    {
        var source = new byte[width * 0x25];
        new SeededRandom(width).NextBytes(source);
        var destination = new byte[source.Length];
        FitsSampleStorage.Copy(source, destination, width);
        var expected = (byte[])source.Clone();
        for (var offset = 0; offset < expected.Length; offset += width)
        {
            Array.Reverse(expected, offset, width);
        }

        await Assert.That(destination.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Writes a small mask with PLIO and reads it back.</summary>
    /// <typeparam name="T">The mask sample type.</typeparam>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Whether the samples survived.</returns>
    private static bool PlioRoundTrip<T>(CancellationToken cancellationToken)
        where T : unmanaged, System.Numerics.INumberBase<T>
    {
        var samples = new T[WideRow * WideRow];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = T.CreateTruncating(index / WideRow);
        }

        var file = new ArrayBufferWriter<byte>();
        FitsImages.EncodeTiledSamples(samples, [WideRow, WideRow], FitsScaling.Identity, FitsTileCompression.Plio, file, cancellationToken);
        var decoded = new T[samples.Length];
        _ = FitsImages.ReadRaw(file.WrittenSpan, decoded, cancellationToken);
        return decoded.AsSpan().SequenceEqual(samples);
    }
}
