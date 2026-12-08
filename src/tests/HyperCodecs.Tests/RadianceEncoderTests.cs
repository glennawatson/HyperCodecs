// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Radiance;

namespace HyperCodecs.Tests;

/// <summary>Checks the Radiance writer's header, scanline packets, and linear sample precision.</summary>
public sealed class RadianceEncoderTests
{
    /// <summary>The number of linear samples in one RGB pixel.</summary>
    private const int Channels = 3;

    /// <summary>The smallest width using four planar runs.</summary>
    private const int PlanarWidth = 8;

    /// <summary>The first scanline width above the planar format limit.</summary>
    private const int WideFlatWidth = 32_768;

    /// <summary>The low binary exponent of the generated linear sample scale.</summary>
    private const int MinimumScaleExponent = -120;

    /// <summary>The number of generated scales before the range wraps.</summary>
    private const int ScaleExponentCount = 240;

    /// <summary>The binary exponent added to the largest component's exponent to obtain half an RGBE quantization interval.</summary>
    private const int HalfIntervalExponentOffset = -8;

    /// <summary>The largest generated width.</summary>
    private const int MaximumFuzzWidth = 143;

    /// <summary>The largest generated height.</summary>
    private const int MaximumFuzzHeight = 9;

    /// <summary>The number of generated HDR images.</summary>
    private const int FuzzCases = 96;

    /// <summary>The reproducible CsCheck seed.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>Gets the exact header of the wide flat fixture.</summary>
    private static ReadOnlySpan<byte> WideHeader => "#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 32768\n"u8;

    /// <summary>Checks the file header and exact flat RGBE words for dark and bright pixels.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task EncodeFlatPixelsWritesKnownRedGreenBlueEWords(CancellationToken cancellationToken)
    {
        const int Width = 3;
        const int HighExponent = 126;
        const float Half = 0.5F;
        const float Quarter = 0.25F;
        var bright = MathF.ScaleB(1F, HighExponent);
        float[] pixels = [1F, Half, Quarter, 0F, 0F, 0F, bright, 0F, 0F];
        var output = new ArrayBufferWriter<byte>();

        RadianceImages.Encode(pixels, new(Width, 1), output, cancellationToken);

        byte[] expected = [.."#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 3\n"u8, 0x80, 0x40, 0x20, 0x81, 0, 0, 0, 0, 0x80, 0, 0, 0xFF];
        await Assert.That(output.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the planar marker and channel order in a uniform row.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task EncodeUniformRowWritesFourPlanarRuns(CancellationToken cancellationToken)
    {
        const float Half = 0.5F;
        const float Quarter = 0.25F;
        var pixels = new float[PlanarWidth * Channels];
        for (var index = 0; index < pixels.Length; index += Channels)
        {
            pixels[index] = 1F;
            pixels[index + 1] = Half;
            pixels[index + (Channels - 1)] = Quarter;
        }

        var output = new ArrayBufferWriter<byte>();
        RadianceImages.Encode(pixels, new(PlanarWidth, 1), output, cancellationToken);

        byte[] expected = [.."#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 8\n"u8, 0x02, 0x02, 0, 0x08, 0x88, 0x80, 0x88, 0x40, 0x88, 0x20, 0x88, 0x81];
        await Assert.That(output.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that a row longer than one run is split into legal packets.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task EncodeLongRunWritesMaximumRunAndLiteralTail(CancellationToken cancellationToken)
    {
        const int Width = 128;
        var output = new ArrayBufferWriter<byte>();
        RadianceImages.Encode(new float[Width * Channels], new(Width, 1), output, cancellationToken);

        byte[] expected =
        [
            .."#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 128\n"u8, 0x02, 0x02, 0, 0x80,
            0xFF, 0, 1, 0, 0xFF, 0, 1, 0, 0xFF, 0, 1, 0, 0xFF, 0, 1, 0,
        ];
        await Assert.That(output.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the lowest nonzero exponent and underflow to black.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task EncodeMinimumExponentPreservesRepresentableSubnormal(CancellationToken cancellationToken)
    {
        const int Width = 2;
        const int MinimumExponent = -128;
        var minimum = MathF.ScaleB(1F, MinimumExponent);
        var output = new ArrayBufferWriter<byte>();

        RadianceImages.Encode([minimum, 0F, 0F, float.Epsilon, 0F, 0F], new(Width, 1), output, cancellationToken);

        byte[] expected = [.."#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 2\n"u8, 0x80, 0, 0, 1, 0, 0, 0, 0];
        await Assert.That(output.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that wide rows exceeding the 15-bit length limit remain flat.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task EncodeOversizedPlanarWidthWritesFlatScanline(CancellationToken cancellationToken)
    {
        var pixels = new float[WideFlatWidth * Channels];
        pixels[0] = 1F;
        var output = new ArrayBufferWriter<byte>();

        RadianceImages.Encode(pixels, new(WideFlatWidth, 1), output, cancellationToken);

        await Assert.That(output.WrittenSpan.StartsWith(WideHeader)).IsTrue();
        await Assert.That(output.WrittenCount).IsEqualTo(WideHeader.Length + (WideFlatWidth * sizeof(uint)));
        await Assert.That(output.WrittenSpan.Slice(WideHeader.Length, sizeof(uint)).SequenceEqual<byte>([0x80, 0, 0, 0x81])).IsTrue();
    }

    /// <summary>Checks sRGB linearization, the declared primaries and exact alpha discard.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task EncodeRedGreenBlueAlphaLinearizesSrgbAndDropsAlpha(CancellationToken cancellationToken)
    {
        const int Width = 2;
        var output = new ArrayBufferWriter<byte>();
        RadianceEncoder.EncodeRedGreenBlueAlpha([0xFF, 0x80, 0, 0, 0xFF, 0x80, 0, 0xFF], new(Width, 1), output, cancellationToken);

        byte[] expected =
        [
            .."#?RADIANCE\nFORMAT=32-bit_rle_rgbe\nPRIMARIES=0.640 0.330 0.300 0.600 0.150 0.060 0.3127 0.3290\n\n-Y 1 +X 2\n"u8,
            0x80, 0x1B, 0, 0x81, 0x80, 0x1B, 0, 0x81,
        ];
        await Assert.That(output.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects negative, nonfinite, and oversized input samples.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task EncodeInvalidSampleThrows(CancellationToken cancellationToken)
    {
        float[] invalidSamples = [-1F, float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue];
        foreach (var sample in invalidSamples)
        {
            var output = new ArrayBufferWriter<byte>();
            await Assert.That(() => RadianceImages.Encode([0F, sample, 0F], new(1, 1), output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>Confirms a canceled operation does not append a header.</summary>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task EncodePrecancelledLeavesDestinationEmpty()
    {
        var output = new ArrayBufferWriter<byte>();
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => RadianceImages.Encode([1F, 0F, 0F], new(1, 1), output, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Decodes bounded generated HDR rasters and checks the shared-exponent error bound.</summary>
    /// <param name="cancellationToken">Cancels the trials.</param>
    /// <returns>A task that completes after the generated trials.</returns>
    [Test]
    public Task EncodeGeneratedHighDynamicRangeRespectsQuantizationBound(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumFuzzWidth], Gen.Int[1, MaximumFuzzHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(bytes => new FuzzSample(size, bytes)))
            .SampleAsync(sample => AssertRoundTripAsync(sample, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);

    /// <summary>Maps generated bytes to linear channels and checks a public HDR round trip.</summary>
    /// <param name="sample">Dimensions and sample source bytes.</param>
    /// <param name="cancellationToken">Cancels the encode and decode.</param>
    /// <returns>A task that completes after verification.</returns>
    private static async Task AssertRoundTripAsync(FuzzSample sample, CancellationToken cancellationToken)
    {
        var (size, bytes) = sample;
        var source = new float[RadianceImages.GetSampleCount(size)];
        var decoded = new float[source.Length];
        FillSource(source, bytes, cancellationToken);

        var output = new ArrayBufferWriter<byte>();
        RadianceImages.Encode(source, size, output, cancellationToken);
        var decodedSize = RadianceImages.Decode(output.WrittenSpan, decoded, cancellationToken);

        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(WithinTolerance(source, decoded, cancellationToken)).IsTrue();
    }

    /// <summary>Generates finite values over a wide exposure range from four bytes per pixel.</summary>
    /// <param name="source">The float samples to populate.</param>
    /// <param name="bytes">Three amplitudes and one exponent per pixel.</param>
    /// <param name="cancellationToken">Cancels sample generation.</param>
    private static void FillSource(Span<float> source, ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        for (var index = 0; index < source.Length; index += Channels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var exponent = MinimumScaleExponent + (bytes[Channels] % ScaleExponentCount);
            for (var component = 0; component < Channels; component++)
            {
                source[index + component] = MathF.ScaleB(bytes[component], exponent);
            }

            bytes = bytes[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Checks each decoded value against half the bin width of its pixel's shared exponent.</summary>
    /// <param name="source">The original floating-point samples.</param>
    /// <param name="decoded">The samples after the RGBE round trip.</param>
    /// <param name="cancellationToken">Cancels comparisons.</param>
    /// <returns>Whether every decoded sample satisfies the error bound.</returns>
    private static bool WithinTolerance(ReadOnlySpan<float> source, ReadOnlySpan<float> decoded, CancellationToken cancellationToken)
    {
        for (var index = 0; index < source.Length; index += Channels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var maximum = MathF.Max(source[index], MathF.Max(source[index + 1], source[index + (Channels - 1)]));
            var tolerance = maximum > 0F ? Math.ScaleB(1D, Math.ILogB(maximum) + HalfIntervalExponentOffset) : 0D;
            for (var component = 0; component < Channels; component++)
            {
                var original = source[index + component];
                var roundTrip = decoded[index + component];
                if (!float.IsFinite(roundTrip) || Math.Abs((double)original - roundTrip) > tolerance)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Pairs a generated image shape with byte-based HDR test data.</summary>
    /// <param name="Size">The width and height.</param>
    /// <param name="Bytes">The three amplitudes and one scale code per pixel.</param>
    private sealed record FuzzSample(ImageSize Size, byte[] Bytes);
}
