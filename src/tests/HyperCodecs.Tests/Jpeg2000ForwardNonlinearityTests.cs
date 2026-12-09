// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks forward point transforms against independently calculated coded samples.</summary>
public sealed class Jpeg2000ForwardNonlinearityTests
{
    /// <summary>The number of values at byte precision.</summary>
    private const int ByteCodes = byte.MaxValue + 1;

    /// <summary>The main-header selector used by these test curves.</summary>
    private const int MainHeader = -1;

    /// <summary>A four-bit coded component.</summary>
    private const int FourBits = 4;

    /// <summary>The type-zero tile override for a four-bit component.</summary>
    private static readonly ReadOnlyMemory<byte> DisableFourBit = new byte[] { 0xFF, 0xFF, 0x03, 0x00 };

    /// <summary>A descending table on the middle third of the coded range with flat tails.</summary>
    private static readonly ReadOnlyMemory<byte> Descending = new byte[]
    {
        0xFF, 0xFF, 0x07, 0x02, 0x00, 0x01, 0x55, 0x55, 0x55, 0x55, 0xAA, 0xAA, 0xAA, 0xAA, 0x08, 0xFF, 0x00,
    };

    /// <summary>A symmetric lookup with signed 16-bit decoded samples.</summary>
    private static readonly ReadOnlyMemory<byte> SignedTriangle = new byte[]
    {
        0xFF, 0xFF, 0x8F, 0x02, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x10, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00,
    };

    /// <summary>A signed 16-bit sign-magnitude transform without any curve parameters.</summary>
    private static readonly ReadOnlyMemory<byte> SignMagnitude = new byte[] { 0xFF, 0xFF, 0x8F, 0x03 };

    /// <summary>Checks the gamma curve at every byte input and two different coded precisions.</summary>
    /// <param name="codedBits">The precision of the component in SIZ.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FourBits)]
    [Arguments(Jpeg2000SamplePrecision.ByteBits)]
    public async Task EncodePackedJpx_Gamma_MatchesTheSquaredCodes(int codedBits, CancellationToken token)
    {
        const int NormalizedDivisor = byte.MaxValue * byte.MaxValue;
        var layout = new Jpeg2000PackedLayout(new(ByteCodes, 1), 1, Jpeg2000SamplePrecision.ByteBits);
        var options = Forward(new(MainHeader, Jpeg2000NonlinearInput.SquareRoot.ToArray()), codedBits, layout.Size);
        Span<byte> samples = stackalloc byte[ByteCodes];
        Span<byte> codes = stackalloc byte[ByteCodes];
        var maximum = (1 << codedBits) - 1;
        for (var sample = 0; sample < samples.Length; sample++)
        {
            samples[sample] = (byte)sample;
            codes[sample] = (byte)Math.Round((double)(sample * sample * maximum) / NormalizedDivisor);
        }

        var matches = ComparePacked(samples, codes, layout, options, token);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Checks exact inversion on a non-monotone table and a clipped descending table with plateaus.</summary>
    /// <param name="descending">Whether the table descends instead of having two branches.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodePackedJpx_Lookup_UsesTheFirstNearestCode(bool descending, CancellationToken token)
    {
        var layout = new Jpeg2000PackedLayout(new(ByteCodes, 1), 1, Jpeg2000SamplePrecision.ByteBits);
        var options = Forward(new(MainHeader, descending ? Descending : Jpeg2000NonlinearInput.Triangle.ToArray()), FourBits, layout.Size);
        Span<byte> samples = stackalloc byte[ByteCodes];
        Span<byte> codes = stackalloc byte[ByteCodes];
        for (var sample = 0; sample < samples.Length; sample++)
        {
            samples[sample] = (byte)sample;
            codes[sample] = NearestFourBit(sample, descending);
        }

        await Assert.That(ComparePacked(samples, codes, layout, options, token)).IsTrue();
    }

    /// <summary>Checks a signed table whose coded and rendered samples exceed the byte map.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarCodestream_SignedLookup_MatchesAnExhaustiveCodeSearch(CancellationToken token)
    {
        const int CodedBits = 10;
        const int SourceStep = ushort.MaxValue / byte.MaxValue;
        var size = new ImageSize(ByteCodes, 1);
        var plane = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.WordBits, true));
        var codedPlane = plane with { Precision = new(CodedBits, false) };
        var options = Forward(new(MainHeader, SignedTriangle), CodedBits, size);
        Span<int> samples = stackalloc int[ByteCodes];
        Span<int> codes = stackalloc int[ByteCodes];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = short.MinValue + (index * SourceStep);
            codes[index] = NearestSigned(samples[index], (1 << CodedBits) - 1);
        }

        var actual = new ArrayBufferWriter<byte>();
        var expected = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [plane], options, actual, token);
        Jpeg2000Encoder.EncodePlanarCodestream(codes, size, [codedPlane], options with { NonlinearCodedPrecisions = default }, expected, token);
        await Assert.That(actual.WrittenSpan.SequenceEqual(expected.WrittenSpan)).IsTrue();
    }

    /// <summary>Checks a disabled tile uses its SIZ range even though the source plane is wider.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackedJpx_TileDisable_ChangesOnlyTheSelectedTile(CancellationToken token)
    {
        const int Width = 4;
        const int TileWidth = 2;
        var layout = new Jpeg2000PackedLayout(new(Width, 1), 1, Jpeg2000SamplePrecision.ByteBits);
        var options = Forward(new(MainHeader, Jpeg2000NonlinearInput.SquareRoot.ToArray()), FourBits, new(TileWidth, 1)) with
        {
            NonlinearTransforms = new Jpeg2000NonlinearTransformSegment[] { new(MainHeader, Jpeg2000NonlinearInput.SquareRoot.ToArray()), new(1, DisableFourBit) },
        };

        await Assert.That(ComparePacked([0x80, 0xFF, 0x0C, 0x0A], [0x04, 0x0F, 0x0C, 0x0A], layout, options, token)).IsTrue();
    }

    /// <summary>Checks forward sign-magnitude conversion preserves every class of signed code.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarCodestream_SignMagnitude_RoundTripsSignedEndpoints(CancellationToken token)
    {
        const int Width = 4;
        var size = new ImageSize(Width, 1);
        var precision = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.WordBits, true);
        var plane = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, precision);
        var options = Jpeg2000EncodingOptions.Default with
        {
            NonlinearTransforms = new Jpeg2000NonlinearTransformSegment[] { new(MainHeader, SignMagnitude) },
            NonlinearCodedPrecisions = new Jpeg2000SamplePrecision[] { precision },
        };
        ReadOnlySpan<int> samples = [short.MinValue, -1, 0, short.MaxValue];
        var encoded = new ArrayBufferWriter<byte>();
        var reference = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [plane], options, encoded, token);
        Jpeg2000Encoder.EncodePlanarCodestream([-1, short.MinValue, 0, short.MaxValue], size, [plane], options with { NonlinearCodedPrecisions = default }, reference, token);
        Span<int> decoded = stackalloc int[Width];
        _ = Jpeg2000Decoder.DecodePlanar(encoded.WrittenSpan, decoded, token);
        var matches = encoded.WrittenSpan.SequenceEqual(reference.WrittenSpan) && decoded.SequenceEqual(samples);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Checks a byte input can be encoded as wider SIZ components before a Part 1 colour transform.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackedJpx_GammaBeforeColourTransform_UsesWideCodedPrecision(CancellationToken token)
    {
        const int CodedBits = 30;
        const int Components = 3;
        const int Width = 2;
        const int Middle = 0x80;
        var size = new ImageSize(Width, 1);
        var precision = new Jpeg2000SamplePrecision(CodedBits, false);
        var options = Forward(new(MainHeader, Jpeg2000NonlinearInput.SquareRoot.ToArray()), CodedBits, size) with
        {
            NonlinearCodedPrecisions = new Jpeg2000SamplePrecision[] { precision, precision, precision },
            ColorTransform = true,
        };
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Srgb, Jpeg2000AlphaAssociation.None, default);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx([0, Middle, byte.MaxValue, Middle, byte.MaxValue, 0], new(size, Components, Jpeg2000SamplePrecision.ByteBits), options, file, writer, token);
        Span<long> decoded = stackalloc long[Components * Width];
        _ = Jpeg2000Decoder.DecodeWidePlanar(writer.WrittenSpan, decoded, token);
        await Assert.That(decoded.SequenceEqual([0, Middle, Middle, byte.MaxValue, byte.MaxValue, 0])).IsTrue();
    }

    /// <summary>Checks a wide irreversible colour transform round trips within the quantizer tolerance.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackedJpx_WideIrreversibleColourTransform_RoundTripsApproximately(CancellationToken token)
    {
        const int CodedBits = 30;
        const int Components = 3;
        const int Width = 2;
        const int Middle = 0x80;
        const float Step = 0.125F;
        const long Tolerance = 0x10;
        var size = new ImageSize(Width, 1);
        var precision = new Jpeg2000SamplePrecision(CodedBits, false);
        var options = Forward(new(MainHeader, Jpeg2000NonlinearInput.SquareRoot.ToArray()), CodedBits, size) with
        {
            NonlinearCodedPrecisions = new Jpeg2000SamplePrecision[] { precision, precision, precision },
            ColorTransform = true,
            QuantizationStep = Step,
        };
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Srgb, Jpeg2000AlphaAssociation.None, default);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx([0, Middle, byte.MaxValue, Middle, byte.MaxValue, 0], new(size, Components, Jpeg2000SamplePrecision.ByteBits), options, file, writer, token);
        var decoded = new long[Components * Width];

        _ = Jpeg2000Decoder.DecodeWidePlanar(writer.WrittenSpan, decoded, token);

        long[] expected = [0, Middle, Middle, byte.MaxValue, byte.MaxValue, 0];
        var close = true;
        for (var index = 0; index < expected.Length; index++)
        {
            close &= Math.Abs(decoded[index] - expected[index]) <= Tolerance;
        }

        await Assert.That(close).IsTrue();
    }

    /// <summary>Checks the RGBA codestream encoder widens its coefficients for coded precisions beyond the native limit.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeCodestream_WideCodedPrecision_UsesWideCoefficients(CancellationToken token)
    {
        const int CodedBits = 30;
        const int Width = 2;
        const int Middle = 0x80;
        var size = new ImageSize(Width, 1);
        var precision = new Jpeg2000SamplePrecision(CodedBits, false);
        var options = Forward(new(MainHeader, Jpeg2000NonlinearInput.SquareRoot.ToArray()), CodedBits, size) with
        {
            NonlinearCodedPrecisions = new Jpeg2000SamplePrecision[] { precision, precision, precision },
        };
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeCodestream([0, Middle, byte.MaxValue, byte.MaxValue, Middle, byte.MaxValue, 0, Middle], size, options, writer, token);
        var decoded = new long[Jpeg2000Header.ColorComponents * Width];

        var information = Jpeg2000Decoder.DecodeWidePlanar(writer.WrittenSpan, decoded, token);

        await Assert.That(information.Components).IsEqualTo(Jpeg2000Header.ColorComponents);
    }

    /// <summary>Creates options for one nonlinear component.</summary>
    /// <param name="transform">The selected curve.</param>
    /// <param name="codedBits">The precision after the forward transform.</param>
    /// <param name="tile">The nominal tile dimensions.</param>
    /// <returns>The forward transform configuration.</returns>
    private static Jpeg2000EncodingOptions Forward(in Jpeg2000NonlinearTransformSegment transform, int codedBits, ImageSize tile) => Jpeg2000EncodingOptions.Default with
    {
        TileSize = tile,
        NonlinearTransforms = new Jpeg2000NonlinearTransformSegment[] { transform },
        NonlinearCodedPrecisions = new Jpeg2000SamplePrecision[] { new(codedBits, false) },
    };

    /// <summary>Compares automatic forward conversion with an explicitly coded reference file.</summary>
    /// <param name="samples">Original byte samples.</param>
    /// <param name="codes">The independently chosen codes in SIZ precision.</param>
    /// <param name="layout">The geometry and precision of the original samples.</param>
    /// <param name="options">The forward point transform options.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>Whether the encoded JPX files agree byte for byte.</returns>
    private static bool ComparePacked(ReadOnlySpan<byte> samples, ReadOnlySpan<byte> codes, in Jpeg2000PackedLayout layout, in Jpeg2000EncodingOptions options, CancellationToken token)
    {
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.None, default);
        var encoded = new ArrayBufferWriter<byte>();
        var reference = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx(samples, layout, options, file, encoded, token);
        var coded = layout with { BitsPerComponent = options.NonlinearCodedPrecisions.Span[0].Bits };
        Jpeg2000Encoder.EncodePackedJpx(codes, coded, options with { NonlinearCodedPrecisions = default }, file, reference, token);
        return encoded.WrittenSpan.SequenceEqual(reference.WrittenSpan);
    }

    /// <summary>Enumerates every possible coded value against an analytical reference curve.</summary>
    /// <param name="sample">The desired byte output.</param>
    /// <param name="descending">Whether to use the clipped descending curve instead of the triangle.</param>
    /// <returns>The lowest code that gives the best reconstruction.</returns>
    private static byte NearestFourBit(int sample, bool descending)
    {
        const int Maximum = (1 << FourBits) - 1;
        const int RangeStart = Maximum / 3;
        const int RangeEnd = Maximum - RangeStart;
        const int DescendingStep = byte.MaxValue / (RangeEnd - RangeStart);
        const int TriangleStep = (byte.MaxValue * 2) / Maximum;
        var bestCode = 0;
        var bestError = int.MaxValue;
        for (var code = 0; code <= Maximum; code++)
        {
            var output = descending
                ? (RangeEnd - Math.Clamp(code, RangeStart, RangeEnd)) * DescendingStep
                : Math.Min(code, Maximum - code) * TriangleStep;
            var error = Math.Abs(output - sample);
            if (error >= bestError)
            {
                continue;
            }

            bestError = error;
            bestCode = code;
        }

        return (byte)bestCode;
    }

    /// <summary>Checks every code on the lower half of the symmetric 16-bit table using integer arithmetic.</summary>
    /// <param name="sample">The desired signed output.</param>
    /// <param name="maximum">The last coded value before biasing.</param>
    /// <returns>The first coded value that reconstructs closest to the source.</returns>
    private static int NearestSigned(int sample, int maximum)
    {
        const int FullTriangleScale = 2 * ushort.MaxValue;
        var half = maximum >> 1;
        var bestCode = 0;
        var bestError = int.MaxValue;
        for (var code = 0; code <= half; code++)
        {
            var output = (((code * FullTriangleScale) + half) / maximum) + short.MinValue;
            var error = Math.Abs(output - sample);
            if (error >= bestError)
            {
                continue;
            }

            bestError = error;
            bestCode = code;
        }

        return bestCode;
    }
}
