// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks Rec. T.814 high throughput block encoding against the high throughput decoder and the Part 1 coder.</summary>
public sealed class Jpeg2000HighThroughputEncoderTests
{
    /// <summary>The fixed CsCheck seed so failures reproduce.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The widest and tallest generated image.</summary>
    private const int MaximumSide = 40;

    /// <summary>The smallest code-block side exponent (four samples).</summary>
    private const int MinimumBlockExponent = 2;

    /// <summary>The largest code-block side exponent (64 samples).</summary>
    private const int MaximumBlockExponent = 6;

    /// <summary>The deepest generated sample precision.</summary>
    private const int MaximumBits = 16;

    /// <summary>The largest generated decomposition count.</summary>
    private const int MaximumLevels = 3;

    /// <summary>The largest generated quality layer count.</summary>
    private const int MaximumLayers = 2;

    /// <summary>The number of generated sample distributions.</summary>
    private const int Shapes = 3;

    /// <summary>The offset of Rsiz in a codestream.</summary>
    private const int ProfileOffset = 6;

    /// <summary>The COD block style byte offset from the COD marker.</summary>
    private const int CodingStyleOffset = 12;

    /// <summary>Gets generated images and coding layouts.</summary>
    private static Gen<HighThroughputCase> Cases { get; } =
        Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Select(
                Gen.Int[0, ushort.MaxValue].Array[size.Width * size.Height],
                Layouts,
                Distributions,
                Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], static (width, height) => new ImageSize(width, height)),
                (raw, layout, sample, tile) => new HighThroughputCase(size, raw, layout, sample, tile)));

    /// <summary>Gets generated decomposition, code-block and layer settings.</summary>
    private static Gen<LayoutSettings> Layouts => Gen.Select(
        Gen.Int[0, MaximumLevels],
        Gen.Int[MinimumBlockExponent, MaximumBlockExponent],
        Gen.Int[MinimumBlockExponent, MaximumBlockExponent],
        Gen.Int[1, MaximumLayers],
        static (levels, width, height, layers) => new LayoutSettings(levels, 1 << width, 1 << height, layers));

    /// <summary>Gets generated precisions and sample distributions.</summary>
    private static Gen<SampleSettings> Distributions => Gen.Select(
        Gen.Int[1, MaximumBits],
        Gen.Bool,
        Gen.Int[0, Shapes - 1],
        Gen.Bool,
        static (bits, signed, shape, causal) => new SampleSettings(bits, signed, shape, causal));

    /// <summary>Checks that every generated image survives high throughput encoding and decoding exactly.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task that completes when the sampled images agree.</returns>
    [Test]
    public async Task EncodePlanarCodestream_GeneratedHighThroughputImage_IsLossless(CancellationToken token)
    {
        const int Trials = 200;
        var checkedCases = 0;
        Cases.Sample(
            sample =>
            {
                checkedCases++;
                return RoundTrips(sample, token);
            },
            seed: Seed,
            iter: Trials,
            threads: 1);
        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Trials);
    }

    /// <summary>Checks samples of 23 through 38 bits, whose subbands need 64-bit MagSgn values on both sides.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task that completes when the sampled images agree.</returns>
    [Test]
    public async Task EncodeWidePlanarCodestream_GeneratedDeepHighThroughputImage_IsLossless(CancellationToken token)
    {
        const int Trials = 120;
        const int MinimumWideBits = 23;
        const int MaximumWideSide = 24;
        var checkedCases = 0;
        Gen.Select(Gen.Int[1, MaximumWideSide], Gen.Int[1, MaximumWideSide], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Select(
                Gen.ULong.Array[size.Width * size.Height],
                Gen.Int[MinimumWideBits, Jpeg2000SamplePrecision.MaximumDeclaredBits],
                Gen.Bool,
                Gen.Int[0, MaximumLevels],
                (raw, bits, signed, levels) => new WideCase(size, raw, bits, signed, levels)))
            .Sample(
                sample =>
                {
                    checkedCases++;
                    return RoundTripsWide(sample, token);
                },
                seed: Seed,
                iter: Trials,
                threads: 1);
        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Trials);
    }

    /// <summary>Checks full-scale alternating deep samples, whose high-pass coefficients reach the T.800 magnitude limit.</summary>
    /// <param name="bits">The sample precision.</param>
    /// <param name="levels">The decomposition count.</param>
    /// <param name="expected">The outcome both coders must reach.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <remarks>QCD can declare at most 37 magnitude planes, so 37-bit signed extremes overflow the first high-pass band in both coders.</remarks>
    [Test]
    [Arguments(23, 0, Jpeg2000HighThroughputWideResult.Lossless)]
    [Arguments(30, 2, Jpeg2000HighThroughputWideResult.Lossless)]
    [Arguments(34, 3, Jpeg2000HighThroughputWideResult.Lossless)]
    [Arguments(37, 0, Jpeg2000HighThroughputWideResult.Lossless)]
    [Arguments(37, 1, Jpeg2000HighThroughputWideResult.OutOfRange)]
    [Arguments(38, 3, Jpeg2000HighThroughputWideResult.OutOfRange)]
    public async Task EncodeWidePlanarCodestream_FullScaleDeepSamples_MatchesThePartOneLimit(int bits, int levels, Jpeg2000HighThroughputWideResult expected, CancellationToken token)
    {
        const int Width = 5;
        const int Height = 11;
        var size = new ImageSize(Width, Height);
        var range = 1L << bits;
        var samples = new long[Width * Height];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (index & 1) == 0 ? -(range >> 1) : (range >> 1) - 1;
        }

        var sample = new WideCase(size, [], bits, true, levels);
        await Assert.That(WideOutcome(samples, sample, false, token)).IsEqualTo(expected);
        await Assert.That(WideOutcome(samples, sample, true, token)).IsEqualTo(expected);
    }

    /// <summary>Checks full-range 16-bit noise, which drives large residuals, U-VLC extensions and long variable length code suffixes.</summary>
    /// <param name="levels">The decomposition count.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(5)]
    public async Task EncodePlanarCodestream_FullRangeNoise_IsLossless(int levels, CancellationToken token)
    {
        const int Side = 128;
        var size = new ImageSize(Side, Side);
        var samples = new int[Side * Side];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (short)Noise(index);
        }

        var encoded = Encode(samples, size, new(MaximumBits, true), HighThroughput(levels, size), token);
        await Assert.That(Decode(encoded, samples.Length, token).AsSpan().SequenceEqual(samples)).IsTrue();
    }

    /// <summary>Checks that the high throughput decode of an irreversible image equals the Part 1 decode of the same quantization indices.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarCodestream_Irreversible_MatchesPartOneReconstruction(CancellationToken token)
    {
        const int Width = 37;
        const int Height = 29;
        const int Levels = 3;
        const float Step = 0.5F;
        var size = new ImageSize(Width, Height);
        var samples = new int[Width * Height];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (byte)Noise(index);
        }

        var partOne = new Jpeg2000EncodingOptions(Levels, size, default, 1, Step);
        var expected = Decode(Encode(samples, size, new(Jpeg2000SamplePrecision.ByteBits, false), partOne, token), samples.Length, token);
        var actual = Decode(Encode(samples, size, new(Jpeg2000SamplePrecision.ByteBits, false), partOne with { HighThroughput = true }, token), samples.Length, token);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the SIZ, CAP and COD declarations of an HTONLY codestream (T.814 A.2 to A.4).</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarCodestream_HighThroughput_DeclaresPartFifteenCapabilities(CancellationToken token)
    {
        const ushort Extended = 0x4000;
        const byte HighThroughputStyle = 0x40;
        const int Width = 9;
        const int Height = 7;
        ReadOnlySpan<byte> capabilities = [0xFF, 0x50, 0x00, 0x08, 0x00, 0x02, 0x00, 0x00];
        ReadOnlySpan<byte> coding = [0xFF, 0x52];
        var size = new ImageSize(Width, Height);
        var samples = new int[size.Width * size.Height];
        samples[^1] = 1;
        var options = HighThroughput(1, size) with { BlockStyle = Jpeg2000BlockStyle.VerticalCausal };
        var encoded = Encode(samples, size, new(Jpeg2000SamplePrecision.ByteBits, false), options, token);
        var codestream = encoded.AsSpan();
        var cap = codestream.IndexOf(capabilities);
        var codingStyleDefault = codestream.IndexOf(coding);
        var profile = BinaryPrimitives.ReadUInt16BigEndian(codestream[ProfileOffset..]);
        var style = codestream[codingStyleDefault + CodingStyleOffset];
        await Assert.That(profile & Extended).IsEqualTo(Extended);
        await Assert.That(cap).IsGreaterThan(0);
        await Assert.That(codingStyleDefault).IsGreaterThan(cap);
        await Assert.That(style).IsEqualTo((byte)(HighThroughputStyle | (byte)Jpeg2000BlockStyle.VerticalCausal));
    }

    /// <summary>Checks that a wrapped high throughput codestream is written as a JPH file and read back.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarJp2_HighThroughput_WritesJphBrand(CancellationToken token)
    {
        const int Width = 11;
        const int Height = 5;
        const int Levels = 2;
        ReadOnlySpan<byte> brand = [0x66, 0x74, 0x79, 0x70, 0x6A, 0x70, 0x68, 0x20];
        var size = new ImageSize(Width, Height);
        var samples = new int[size.Width * size.Height];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (byte)Noise(index);
        }

        var planes = new Jpeg2000ComponentPlane[] { new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)) };
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarJp2(samples, size, planes, HighThroughput(Levels, size), new(Jpeg2000ColorSpace.Grayscale, default, default), writer, token);
        var hasBrand = writer.WrittenSpan.IndexOf(brand) >= 0;
        var decoded = Decode(writer.WrittenSpan.ToArray(), samples.Length, token);
        await Assert.That(hasBrand).IsTrue();
        await Assert.That(decoded.AsSpan().SequenceEqual(samples)).IsTrue();
    }

    /// <summary>Checks that block styles high throughput coding cannot represent are rejected before any output.</summary>
    /// <param name="style">The rejected Part 1 flag.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000BlockStyle.Bypass)]
    [Arguments(Jpeg2000BlockStyle.TerminateEachPass)]
    [Arguments(Jpeg2000BlockStyle.SegmentationSymbols)]
    public async Task EncodePlanarCodestream_HighThroughputWithPartOneStyle_Throws(Jpeg2000BlockStyle style, CancellationToken token)
    {
        const int Side = 4;
        var size = new ImageSize(Side, Side);
        var options = HighThroughput(0, size) with { BlockStyle = style };
        var planes = new Jpeg2000ComponentPlane[] { new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)) };
        var samples = new int[size.Width * size.Height];
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, writer, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Encodes, decodes and compares one generated case.</summary>
    /// <param name="sample">The generated case.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether the decoded samples equal the input.</returns>
    private static bool RoundTrips(HighThroughputCase sample, CancellationToken token)
    {
        var precision = new Jpeg2000SamplePrecision(sample.Samples.Bits, sample.Samples.Signed);
        var samples = Shape(sample.Raw, sample.Size, sample.Samples);
        var tile = new ImageSize(Math.Max(sample.Tile.Width, sample.Size.Width >> 1), Math.Max(sample.Tile.Height, sample.Size.Height >> 1));
        var options = new Jpeg2000EncodingOptions(sample.Layout.Levels, tile, default, (ushort)sample.Layout.Layers, 0)
        {
            HighThroughput = true,
            CodeBlockSize = new(sample.Layout.BlockWidth, sample.Layout.BlockHeight),
            BlockStyle = sample.Samples.VerticalCausal ? Jpeg2000BlockStyle.VerticalCausal : null,
        };
        var encoded = Encode(samples, sample.Size, precision, options, token);
        var decoded = Decode(encoded, samples.Length, token);
        var wide = new long[samples.Length];
        _ = Jpeg2000Decoder.DecodeWidePlanar(encoded, wide, token);
        return decoded.AsSpan().SequenceEqual(samples) && SameValues(wide, samples);
    }

    /// <summary>Checks that 64-bit samples hold the same values as 32-bit samples.</summary>
    /// <param name="wide">The 64-bit samples.</param>
    /// <param name="narrow">The 32-bit samples.</param>
    /// <returns>Whether every value matches.</returns>
    private static bool SameValues(long[] wide, int[] narrow)
    {
        for (var index = 0; index < narrow.Length; index++)
        {
            if (wide[index] != narrow[index])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks that high throughput and Part 1 agree on deep samples: both reject the same overflow, otherwise high throughput is lossless.</summary>
    /// <param name="sample">The generated deep case.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether the high throughput outcome matches the Part 1 outcome and is not a mismatch.</returns>
    private static bool RoundTripsWide(WideCase sample, CancellationToken token)
    {
        var range = 1L << sample.Bits;
        var low = sample.Signed ? -(range >> 1) : 0;
        var samples = new long[sample.Raw.Length];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = low + (long)(sample.Raw[index] % (ulong)range);
        }

        var outcome = WideOutcome(samples, sample, true, token);
        return outcome != Jpeg2000HighThroughputWideResult.Mismatch && outcome == WideOutcome(samples, sample, false, token);
    }

    /// <summary>Encodes deep samples with either coder and decodes them through the 64-bit path.</summary>
    /// <param name="samples">The samples.</param>
    /// <param name="sample">The size, precision and levels.</param>
    /// <param name="highThroughput">Whether to use the high throughput coder.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether the image round-tripped, changed or was rejected as out of range.</returns>
    private static Jpeg2000HighThroughputWideResult WideOutcome(long[] samples, WideCase sample, bool highThroughput, CancellationToken token)
    {
        var planes = new Jpeg2000ComponentPlane[] { new(sample.Size, 0, 0, 0, 1, 1, new(sample.Bits, sample.Signed)) };
        var options = new Jpeg2000EncodingOptions(sample.Levels, sample.Size, default, 1, 0) { HighThroughput = highThroughput };
        var writer = new ArrayBufferWriter<byte>();
        try
        {
            Jpeg2000Encoder.EncodeWidePlanarCodestream(samples, sample.Size, planes, options, writer, token);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Jpeg2000HighThroughputWideResult.OutOfRange;
        }

        var decoded = new long[samples.Length];
        _ = Jpeg2000Decoder.DecodeWidePlanar(writer.WrittenSpan, decoded, token);
        return decoded.AsSpan().SequenceEqual(samples) ? Jpeg2000HighThroughputWideResult.Lossless : Jpeg2000HighThroughputWideResult.Mismatch;
    }

    /// <summary>Maps raw generated values into a dense, sparse or smooth image of the requested precision.</summary>
    /// <param name="raw">Uniform values from 0 through 65535.</param>
    /// <param name="size">The image size.</param>
    /// <param name="settings">The precision and distribution.</param>
    /// <returns>The samples.</returns>
    private static int[] Shape(int[] raw, ImageSize size, SampleSettings settings)
    {
        const int SparseRatio = 8;
        const int SmoothNoiseBits = 2;
        var range = 1 << settings.Bits;
        var low = settings.Signed ? -(range >> 1) : 0;
        var samples = new int[raw.Length];
        for (var index = 0; index < raw.Length; index++)
        {
            var value = settings.Shape switch
            {
                0 => raw[index] % range,
                1 => raw[index] % SparseRatio == 0 ? raw[index] % range : range >> 1,
                _ => ((((index % size.Width) + (index / size.Width)) * range / (size.Width + size.Height)) + (raw[index] & ((1 << SmoothNoiseBits) - 1))) % range,
            };
            samples[index] = low + value;
        }

        return samples;
    }

    /// <summary>Creates high throughput options for one tile.</summary>
    /// <param name="levels">The decomposition count.</param>
    /// <param name="size">The image and tile size.</param>
    /// <returns>The options.</returns>
    private static Jpeg2000EncodingOptions HighThroughput(int levels, ImageSize size) => new(levels, size, default, 1, 0) { HighThroughput = true };

    /// <summary>Gives a repeatable, well-mixed 32-bit value for a sample index (Knuth multiplicative hashing).</summary>
    /// <param name="index">The sample index.</param>
    /// <returns>The upper 16 bits of the hash, so casts to byte or short spread over the full range.</returns>
    private static int Noise(int index) => (int)(((uint)index * 0x9E3779B1U) >> 0x10);

    /// <summary>Encodes one native plane.</summary>
    /// <param name="samples">The samples.</param>
    /// <param name="size">The image size.</param>
    /// <param name="precision">The sample precision.</param>
    /// <param name="options">The coding options.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Encode(int[] samples, ImageSize size, Jpeg2000SamplePrecision precision, in Jpeg2000EncodingOptions options, CancellationToken token)
    {
        var planes = new Jpeg2000ComponentPlane[] { new(size, 0, 0, 0, 1, 1, precision) };
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, writer, token);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Decodes all native samples.</summary>
    /// <param name="encoded">The codestream or file.</param>
    /// <param name="count">The number of samples.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The samples.</returns>
    private static int[] Decode(byte[] encoded, int count, CancellationToken token)
    {
        var output = new int[count];
        _ = Jpeg2000Decoder.DecodePlanar(encoded, output, token);
        return output;
    }

    /// <summary>The decomposition and code-block layout of a generated case.</summary>
    /// <param name="Levels">The decomposition count.</param>
    /// <param name="BlockWidth">The nominal code-block width.</param>
    /// <param name="BlockHeight">The nominal code-block height.</param>
    /// <param name="Layers">The quality layer count.</param>
    private sealed record LayoutSettings(int Levels, int BlockWidth, int BlockHeight, int Layers);

    /// <summary>The sample distribution of a generated case.</summary>
    /// <param name="Bits">The sample precision.</param>
    /// <param name="Signed">Whether samples are signed.</param>
    /// <param name="Shape">Zero for noise, one for sparse, two for smooth.</param>
    /// <param name="VerticalCausal">Whether to signal vertically causal contexts.</param>
    private sealed record SampleSettings(int Bits, bool Signed, int Shape, bool VerticalCausal);

    /// <summary>One generated high throughput round-trip case.</summary>
    /// <param name="Size">The image size.</param>
    /// <param name="Raw">The uniform raw values.</param>
    /// <param name="Layout">The coding layout.</param>
    /// <param name="Samples">The sample distribution.</param>
    /// <param name="Tile">The requested tile size before clamping.</param>
    private sealed record HighThroughputCase(ImageSize Size, int[] Raw, LayoutSettings Layout, SampleSettings Samples, ImageSize Tile);

    /// <summary>One generated deep-sample high throughput case.</summary>
    /// <param name="Size">The image size.</param>
    /// <param name="Raw">Uniform raw values reduced to the precision.</param>
    /// <param name="Bits">The sample precision, beyond the 32-bit high throughput path.</param>
    /// <param name="Signed">Whether samples are signed.</param>
    /// <param name="Levels">The decomposition count.</param>
    private sealed record WideCase(ImageSize Size, ulong[] Raw, int Bits, bool Signed, int Levels);
}
