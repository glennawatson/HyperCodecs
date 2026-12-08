// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks configurable baseline JPEG quality, chroma resolution and grayscale.</summary>
public sealed class JpegSamplingTests
{
    /// <summary>The number of generated images per sampling profile.</summary>
    private const int Cases = 64;

    /// <summary>The largest generated width or height.</summary>
    private const int LargestEdge = 41;

    /// <summary>The quality used for precise gray and marker checks.</summary>
    private const int MaximumQuality = 100;

    /// <summary>The deterministic seed for odd dimensions and random pixels.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>Exercises complete and partial coding units, including units of an odd number of blocks.</summary>
    private static readonly ImageSize OddSize = new(19, 27);

    /// <summary>Checks the actual frame descriptors and RGB values after decoding a uniform colour.</summary>
    /// <param name="subsampling">The requested colour profile.</param>
    /// <param name="lumaFactors">The expected SOF0 luminance sampling byte.</param>
    /// <param name="cancellationToken">Cancels JPEG processing.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(JpegChromaSubsampling.Yuv444, 0x11)]
    [Arguments(JpegChromaSubsampling.Yuv422, 0x21)]
    [Arguments(JpegChromaSubsampling.Yuv420, 0x22)]
    public async Task Encode_ColourSampling_WritesExpectedFrame(JpegChromaSubsampling subsampling, int lumaFactors, CancellationToken cancellationToken)
    {
        ReadOnlySpan<byte> colour = [0xCA, 0x4B, 0x29, 0];
        var pixels = new byte[OddSize.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            colour.CopyTo(pixels.AsSpan(offset));
        }

        var encoded = new ArrayBufferWriter<byte>();
        JpegEncoder.Encode(pixels, OddSize, MaximumQuality, subsampling, encoded, cancellationToken);
        var frame = GetSegment(encoded.WrittenSpan, JpegMarker.StartOfFrame0);
        ReadOnlySpan<byte> components = [0x03, 0x01, (byte)lumaFactors, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01];
        var descriptorsMatch = frame.EndsWith(components);
        var decoded = new byte[pixels.Length];
        var size = ImageDecoders.Decode(encoded.WrittenMemory, decoded, cancellationToken);
        var matches = MatchesColour(decoded, colour);

        await Assert.That(descriptorsMatch).IsTrue();
        await Assert.That(size).IsEqualTo(OddSize);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Checks that Gray8 writes no chroma components or unused tables.</summary>
    /// <param name="cancellationToken">Cancels JPEG processing.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task EncodeGray_UsesOnlyLuminanceTables(CancellationToken cancellationToken)
    {
        const byte Gray = 0xAB;
        var gray = new byte[OddSize.Width * OddSize.Height];
        gray.AsSpan().Fill(Gray);
        var encoded = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeGray(gray, OddSize, MaximumQuality, encoded, cancellationToken);
        var defineQuantizationTable = GetSegment(encoded.WrittenSpan, JpegMarker.DefineQuantisationTable);
        var unitSteps = defineQuantizationTable.Length == JpegDiscreteCosineTransformOrder.Coefficients + 1
            && defineQuantizationTable[0] == 0
            && !defineQuantizationTable[1..].ContainsAnyExcept((byte)1);
        var defineHuffmanTable = GetSegment(encoded.WrittenSpan, JpegMarker.DefineHuffmanTable);
        var huffman = HasOnlyLumaHuffmanTables(defineHuffmanTable);
        var frame = GetSegment(encoded.WrittenSpan, JpegMarker.StartOfFrame0);
        var singleComponent = frame.EndsWith("\u0001\u0001\u0011\0"u8);
        var scan = GetSegment(encoded.WrittenSpan, JpegMarker.StartOfScan);
        var singleScan = scan.SequenceEqual("\u0001\u0001\0\0?\0"u8);
        var decoded = new byte[OddSize.RedGreenBlueAlphaByteCount];
        var size = ImageDecoders.Decode(encoded.WrittenMemory, decoded, cancellationToken);

        await Assert.That(unitSteps).IsTrue();
        await Assert.That(huffman).IsTrue();
        await Assert.That(singleComponent).IsTrue();
        await Assert.That(singleScan).IsTrue();
        await Assert.That(size).IsEqualTo(OddSize);
        await Assert.That(MatchesColour(decoded, [Gray, Gray, Gray])).IsTrue();
    }

    /// <summary>Checks the two limits and the midpoint of the Annex K table scale.</summary>
    /// <param name="quality">The quality to encode.</param>
    /// <param name="firstStep">The expected average entry in the luminance table.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(1, 255)]
    [Arguments(25, 32)]
    [Arguments(50, 16)]
    [Arguments(90, 3)]
    [Arguments(MaximumQuality, 1)]
    public async Task EncodeGray_QualityControlsQuantisation(int quality, int firstStep, CancellationToken cancellationToken)
    {
        var encoded = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeGray([0x80], new(1, 1), quality, encoded, cancellationToken);
        var actual = GetSegment(encoded.WrittenSpan, JpegMarker.DefineQuantisationTable)[1];
        await Assert.That((int)actual).IsEqualTo(firstStep);
    }

    /// <summary>Checks generated images covering interior blocks, edge padding and every quality.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    [Test]
    public void Encode_GeneratedPixels_DecodeAtEverySampling(CancellationToken cancellationToken)
    {
        var generated = Gen.Select(
            Gen.Int[1, LargestEdge],
            Gen.Int[1, LargestEdge],
            Gen.Int[1, MaximumQuality],
            Gen.Int,
            static (width, height, quality, seed) => new GeneratedImage(new(width, height), quality, seed));
        generated.Sample(image => RoundTrips(image, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks invalid sizes, inputs and quality without advancing the writer.</summary>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <param name="quality">The requested quality.</param>
    /// <param name="bytes">The number of supplied gray bytes.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(0, 1, MaximumQuality, 0)]
    [Arguments(65_536, 1, MaximumQuality, 0)]
    [Arguments(1, 0, MaximumQuality, 0)]
    [Arguments(1, 65_536, MaximumQuality, 0)]
    [Arguments(1, 1, 0, 1)]
    [Arguments(1, 1, 101, 1)]
    [Arguments(1, 1, MaximumQuality, 0)]
    [Arguments(1, 1, MaximumQuality, 2)]
    [Arguments(ushort.MaxValue, ushort.MaxValue, MaximumQuality, 0)]
    public async Task EncodeGray_InvalidInput_DoesNotWrite(int width, int height, int quality, int bytes, CancellationToken cancellationToken)
    {
        var encoded = new ArrayBufferWriter<byte>();
        var pixels = new byte[bytes];
        await Assert.That(() => JpegEncoder.EncodeGray(pixels, new(width, height), quality, encoded, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(encoded.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that invalid colour sampling does not write a file signature.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Encode_UnknownSampling_DoesNotWrite(CancellationToken cancellationToken)
    {
        const JpegChromaSubsampling Unknown = (JpegChromaSubsampling)byte.MaxValue;
        var encoded = new ArrayBufferWriter<byte>();
        await Assert.That(() => JpegEncoder.Encode([0, 0, 0, 0], new(1, 1), MaximumQuality, Unknown, encoded, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(encoded.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that cancellation is observed before the grayscale file signature.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task EncodeGray_PreCancelled_DoesNotWrite()
    {
        var encoded = new ArrayBufferWriter<byte>();
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => JpegEncoder.EncodeGray([0], new(1, 1), MaximumQuality, encoded, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(encoded.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks chroma box placement, sampling and rounding for a signed sample ramp.</summary>
    /// <param name="vertical">The number of input rows per output row.</param>
    /// <param name="roundingOffset">The rounded average of the offsets within each box.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(2, 3)]
    public async Task ReduceTile_SignedSampleRamp_AveragesBoxesInPlace(int vertical, int roundingOffset)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        const int RowStep = 5;
        const int Half = JpegEncoderSampling.HalfChroma;
        const int Start = -40;
        var source = new float[JpegDiscreteCosineTransformOrder.Coefficients];
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                source[(y * Side) + x] = Start + (y * RowStep) + x;
            }
        }

        var target = new float[source.Length];
        var expected = new float[source.Length];
        for (var y = 0; y < Side / vertical; y++)
        {
            for (var x = 0; x < Side / Half; x++)
            {
                expected[(y * Side) + x] = Start + (y * vertical * RowStep) + (x * Half) + roundingOffset;
            }
        }

        JpegEncoderChroma.ReduceTile(source, target, vertical);
        await Assert.That(target.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Gets a marker payload before the entropy-coded data.</summary>
    /// <param name="jpeg">The JPEG file.</param>
    /// <param name="expected">The marker to find.</param>
    /// <returns>The marker payload, or an empty span when absent.</returns>
    internal static ReadOnlySpan<byte> GetSegment(ReadOnlySpan<byte> jpeg, JpegMarker expected)
    {
        var source = jpeg[sizeof(ushort)..];
        while (!source.IsEmpty)
        {
            var marker = JpegHeader.ReadMarker(ref source);
            var section = JpegHeader.ReadSegment(ref source);
            if (marker == expected)
            {
                return section;
            }

            if (marker == JpegMarker.StartOfScan)
            {
                break;
            }
        }

        return [];
    }

    /// <summary>Checks for exactly the published average and detail luminance tables.</summary>
    /// <param name="huffman">The emitted DHT payload.</param>
    /// <returns>Whether all definitions match and no chroma table follows.</returns>
    private static bool HasOnlyLumaHuffmanTables(ReadOnlySpan<byte> huffman)
    {
        var constantCoefficientTable = JpegEncoderTables.HuffmanDefinition(0);
        var remainingCoefficientsTable = JpegEncoderTables.HuffmanDefinition(JpegEncoderTables.TablePairs);
        return huffman.StartsWith(constantCoefficientTable) && huffman[constantCoefficientTable.Length..].SequenceEqual(remainingCoefficientsTable);
    }

    /// <summary>Checks the maximum rounding error of each decoded RGB channel.</summary>
    /// <param name="redGreenBlueAlpha">The decoded opaque pixels.</param>
    /// <param name="colour">The expected RGB channels.</param>
    /// <returns>Whether every pixel agrees within one eight-bit step.</returns>
    private static bool MatchesColour(ReadOnlySpan<byte> redGreenBlueAlpha, ReadOnlySpan<byte> colour)
    {
        for (var offset = 0; offset < redGreenBlueAlpha.Length; offset += ImageSize.PixelBytes)
        {
            for (var channel = 0; channel < JpegEncoderSampling.ColourComponents; channel++)
            {
                if (Math.Abs(redGreenBlueAlpha[offset + channel] - colour[channel]) > 1)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Encodes the same generated raster according to each scan layout.</summary>
    /// <param name="image">The generated raster parameters.</param>
    /// <param name="cancellationToken">Cancels JPEG processing.</param>
    /// <returns>Whether each profile decodes at the encoded size.</returns>
    private static bool RoundTrips(GeneratedImage image, CancellationToken cancellationToken)
    {
        var pixels = new byte[image.Size.RedGreenBlueAlphaByteCount];
        new SeededRandom(image.Seed).NextBytes(pixels);
        var decoded = new byte[pixels.Length];
        var encoded = new ArrayBufferWriter<byte>();
        foreach (var sampling in Enum.GetValues<JpegChromaSubsampling>())
        {
            encoded.ResetWrittenCount();
            JpegEncoder.Encode(pixels, image.Size, image.Quality, sampling, encoded, cancellationToken);
            if (ImageDecoders.Decode(encoded.WrittenMemory, decoded, cancellationToken) != image.Size)
            {
                return false;
            }
        }

        encoded.ResetWrittenCount();
        JpegEncoder.EncodeGray(pixels.AsSpan(0, image.Size.Width * image.Size.Height), image.Size, image.Quality, encoded, cancellationToken);
        return ImageDecoders.Decode(encoded.WrittenMemory, decoded, cancellationToken) == image.Size;
    }

    /// <summary>The input used for one generated JPEG.</summary>
    /// <param name="Size">The input dimensions.</param>
    /// <param name="Quality">The requested quality.</param>
    /// <param name="Seed">The seed for the input samples.</param>
    private readonly record struct GeneratedImage(ImageSize Size, int Quality, int Seed);
}
