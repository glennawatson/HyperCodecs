// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Icc;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks that JPX Lab codes map to physical colour at their native precision.</summary>
public sealed class Jpeg2000LabRowsTests
{
    /// <summary>The index of the b* channel in a direct CIELab image.</summary>
    private const int B = PackedRgbSamples.PixelBytes - 1;

    /// <summary>The default unsigned encoding of a* = 0 at eight bits.</summary>
    private const byte NeutralA = 128;

    /// <summary>The default unsigned encoding of b* = 0 at eight bits.</summary>
    private const byte NeutralB = 96;

    /// <summary>The source luminance value used for a mid-grey.</summary>
    private const byte MidLightness = 128;

    /// <summary>The default physical range of L*.</summary>
    private const uint LRange = 100;

    /// <summary>The default physical range of a*.</summary>
    private const uint ARange = 170;

    /// <summary>The default physical range of b*.</summary>
    private const uint BRange = 200;

    /// <summary>The named D50 illuminant code.</summary>
    private const uint D50 = 0x0044_3530;

    /// <summary>The named D65 illuminant code.</summary>
    private const uint D65 = 0x0044_3635;

    /// <summary>A white expressed by colour temperature, not by chromaticity.</summary>
    private const uint Temperature = 0x4354_1D4C;

    /// <summary>Checks black, white and a mid-grey against the default ITU Lab encoding.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CopyLabRowAsRgb_DefaultParameters_PreserveNeutrals(CancellationToken token)
    {
        const byte Grey = 119;
        var file = Encode([0, NeutralA, NeutralB, byte.MaxValue, NeutralA, NeutralB, MidLightness, NeutralA, NeutralB], PackedRgbSamples.PixelBytes, null, token);
        var result = new byte[PackedRgbSamples.PixelBytes * PackedRgbSamples.PixelBytes];
        Convert(file, default, result, [], premultiplied: false, token);
        await Assert.That(result.AsSpan().SequenceEqual<byte>([0, 0, 0, byte.MaxValue, byte.MaxValue, byte.MaxValue, Grey, Grey, Grey])).IsTrue();

        var rgba = new byte[PackedRgbSamples.PixelBytes * ImageSize.PixelBytes];
        var size = ImageDecoders.Decode(file, rgba, token);
        await Assert.That(size).IsEqualTo(new(PackedRgbSamples.PixelBytes, 1));
        await Assert.That(rgba.AsSpan().SequenceEqual<byte>([0, 0, 0, byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue, Grey, Grey, Grey, byte.MaxValue])).IsTrue();
    }

    /// <summary>Checks that a non-D50 source white still maps to neutral display RGB.</summary>
    /// <param name="illuminant">The T.801 enumerated illuminant.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(D50)]
    [Arguments(D65)]
    [Arguments(0x0044_3735U)]
    [Arguments(0x0000_5341U)]
    [Arguments(0x0000_5343U)]
    [Arguments(0x0000_4632U)]
    [Arguments(0x0000_4637U)]
    [Arguments(0x0046_3131U)]
    public async Task CopyLabRowAsRgb_ExplicitIlluminant_AdaptsSourceWhite(uint illuminant, CancellationToken token)
    {
        var file = Encode([byte.MaxValue, NeutralA, NeutralB], PackedRgbSamples.PixelBytes, StandardParameters(illuminant), token);
        var result = new byte[PackedRgbSamples.PixelBytes];
        Convert(file, default, result, [], premultiplied: false, token);
        await Assert.That(result.AsSpan().IndexOfAnyExcept(byte.MaxValue)).IsEqualTo(-1);
    }

    /// <summary>Checks a colour-temperature declaration with no chromaticity and with an explicit white.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CopyLabRowAsRgb_Temperature_UsesExplicitWhite(CancellationToken token)
    {
        const double D75X = 0.94972;
        const double D75Z = 1.22638;
        var file = Encode([byte.MaxValue, NeutralA, NeutralB], PackedRgbSamples.PixelBytes, StandardParameters(Temperature), token);
        var result = new byte[PackedRgbSamples.PixelBytes];
        await Assert.That(() => Convert(file, default, result, [], premultiplied: false, token)).Throws<NotSupportedException>();
        await Assert.That(() => Convert(file, new IccXyz(-1, 1, 1), result, [], premultiplied: false, token)).Throws<ArgumentOutOfRangeException>();
        Convert(file, new IccXyz(D75X, 1, D75Z), result, [], premultiplied: false, token);
        await Assert.That(result.AsSpan().IndexOfAnyExcept(byte.MaxValue)).IsEqualTo(-1);
    }

    /// <summary>Checks lossless alpha removal on stored codes and black at zero opacity.</summary>
    /// <param name="width">The row width, including scalar-only and SIMD groups with a tail.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(5)]
    public async Task CopyLabRowAsRgb_AssociatedAlpha_RecoversBeforeApplyingOffsets(int width, CancellationToken token)
    {
        const byte Partial = 85;
        const byte AlphaSentinel = 7;
        const int RedGreenOffset = 120;
        const int InverseAlpha = 3;
        var parameters = StandardParameters(D50) with { A = new(ARange, RedGreenOffset) };
        var packed = new byte[width * ImageSize.PixelBytes];
        ReadOnlySpan<byte> associated = [Partial, RedGreenOffset / InverseAlpha, NeutralB / InverseAlpha, Partial];
        associated.CopyTo(packed);
        associated.CopyTo(packed.AsSpan(packed.Length - ImageSize.PixelBytes));
        var file = Encode(packed, ImageSize.PixelBytes, parameters, token);
        var result = new byte[PackedRgbSamples.PixelBytes * width];
        var expected = new byte[result.Length];
        expected.AsSpan(0, PackedRgbSamples.PixelBytes).Fill(byte.MaxValue);
        expected.AsSpan(expected.Length - PackedRgbSamples.PixelBytes).Fill(byte.MaxValue);
        var opacity = new byte[width + 1];
        var expectedOpacity = new byte[width + 1];
        opacity[^1] = AlphaSentinel;
        expectedOpacity[0] = Partial;
        expectedOpacity[width - 1] = Partial;
        expectedOpacity[^1] = AlphaSentinel;
        Convert(file, default, result, opacity, premultiplied: true, token);
        await Assert.That(result.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(opacity.AsSpan().SequenceEqual(expectedOpacity)).IsTrue();

        var rgba = new byte[packed.Length];
        _ = ImageDecoders.Decode(file, rgba, token);
        for (var x = 0; x < width; x++)
        {
            var index = x * ImageSize.PixelBytes;
            await Assert.That(rgba.AsSpan(index, PackedRgbSamples.PixelBytes).SequenceEqual(expected.AsSpan(x * PackedRgbSamples.PixelBytes, PackedRgbSamples.PixelBytes))).IsTrue();
            await Assert.That(rgba[index + PackedRgbSamples.PixelBytes]).IsEqualTo(expectedOpacity[x]);
        }
    }

    /// <summary>Checks equation M-18's nominal signed maximum and offset scale without byte normalization.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CopyLabRowAsRgb_SignedOpponentComponents_UsesSignedOffsets(CancellationToken token)
    {
        const int SignedA = 27;
        const int SignedB = -19;
        const int AOffset = 54;
        const int BOffset = 0;
        const int SignedMaximum = 127;
        const int ExpectedLight = 119;
        var planes = new Jpeg2000ComponentPlane[]
        {
            new(new(1, 1), 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)),
            new(new(1, 1), 1, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, true)),
            new(new(1, 1), B, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, true)),
        };
        var parameters = new Jpeg2000CieLabParameters(new(LRange, 0), new(ARange, AOffset), new(0, BOffset), D50);
        var writer = new ArrayBufferWriter<byte>();
        var options = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CieLab, default, default) { CieLabParameters = parameters };
        Jpeg2000Encoder.EncodePlanarJpx([MidLightness, SignedA, SignedB], new(1, 1), planes, Jpeg2000EncodingOptions.Default, options, writer, token);
        var result = new byte[PackedRgbSamples.PixelBytes];
        Convert(writer.WrittenSpan, default, result, [], premultiplied: false, token);
        await Assert.That(result.AsSpan().SequenceEqual<byte>([ExpectedLight, ExpectedLight, ExpectedLight])).IsTrue();

        var decoded = Jpeg2000Decoder.GetFileMetadata(writer.WrittenSpan, token);
        await Assert.That(decoded.GetChannelPrecision(1).Maximum - decoded.GetChannelPrecision(1).Midpoint).IsEqualTo(SignedMaximum);
    }

    /// <summary>Checks generated rows against an independent analytic Lab to sRGB calculation.</summary>
    /// <param name="token">Cancels the test.</param>
    [Test]
    public void CopyLabRowAsRgb_GeneratedNativeCodes_MatchReference(CancellationToken token)
    {
        const int Width = 37;
        const int Cases = 125;
        Gen.Byte.Array[Width * PackedRgbSamples.PixelBytes].Sample(bytes => MatchesReference(bytes, token), iter: Cases, threads: 1);
    }

    /// <summary>Encodes original native bytes as a CIELab JPX image.</summary>
    /// <param name="source">The interleaved samples.</param>
    /// <param name="channels">The component count.</param>
    /// <param name="parameters">Optional Lab parameters.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The complete JPX image.</returns>
    private static byte[] Encode(ReadOnlySpan<byte> source, int channels, Jpeg2000CieLabParameters? parameters, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        var association = channels == ImageSize.PixelBytes ? Jpeg2000AlphaAssociation.Premultiplied : default;
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CieLab, association, default) { CieLabParameters = parameters };
        Jpeg2000Encoder.EncodePackedJpx(source, new(new(source.Length / channels, 1), channels, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, file, writer, token);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Decodes a complete JPX file and projects its first row through the public Lab API.</summary>
    /// <param name="file">The JPX source.</param>
    /// <param name="white">An optional white supplied by the caller.</param>
    /// <param name="output">The RGB output.</param>
    /// <param name="opacity">An optional output mask.</param>
    /// <param name="premultiplied">Whether samples in the file are associated with alpha.</param>
    /// <param name="token">Cancels image decoding or conversion.</param>
    private static void Convert(ReadOnlySpan<byte> file, IccXyz? white, Span<byte> output, Span<byte> opacity, bool premultiplied, CancellationToken token)
    {
        var metadata = Jpeg2000Decoder.GetFileMetadata(file, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[ImageSize.PixelBytes];
        var info = Jpeg2000Decoder.GetPlanarInfo(metadata.Codestream, planes, token);
        var samples = new int[info.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token);
        var colors = metadata.GetColorSpecifications(token);
        _ = colors.MoveNext();
        var layout = new Jpeg2000CieLabLayout(0, 1, B, colors.Current.CieLabParameters) { ReferenceWhite = white };
        var rows = Jpeg2000SampleRows.Create(metadata, info, planes, samples, [], token);
        if (opacity.IsEmpty)
        {
            rows.CopyLabRowAsRgb(0, layout, output, token);
            return;
        }

        rows.CopyLabRowAsRgb(0, layout, output, ImageSize.PixelBytes - 1, premultiplied, opacity, token);
    }

    /// <summary>Returns the usual eight-bit range/offset values with an explicit white.</summary>
    /// <param name="code">The wire illuminant code.</param>
    /// <returns>The JPX Lab parameters.</returns>
    private static Jpeg2000CieLabParameters StandardParameters(uint code) => new(new(LRange, 0), new(ARange, NeutralA), new(BRange, NeutralB), code);

    /// <summary>Checks a generated JPX row against a scalar reference with the exact transfer curve.</summary>
    /// <param name="samples">The original interleaved Lab codes.</param>
    /// <param name="token">Cancels decoding or encoding.</param>
    /// <returns>Whether every byte is within rounding distance of the reference.</returns>
    private static bool MatchesReference(byte[] samples, CancellationToken token)
    {
        var expected = new byte[samples.Length];
        var result = new byte[samples.Length];
        Convert(Encode(samples, PackedRgbSamples.PixelBytes, null, token), default, result, [], premultiplied: false, token);
        for (var x = 0; x < samples.Length; x += PackedRgbSamples.PixelBytes)
        {
            WriteReference(samples.AsSpan(x), expected.AsSpan(x));
        }

        for (var x = 0; x < result.Length; x++)
        {
            if (Math.Abs(result[x] - expected[x]) > 1)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Computes the expected RGB value from the standard eight-bit Lab defaults.</summary>
    /// <param name="sample">The input Lab codes.</param>
    /// <param name="result">Receives packed sRGB bytes.</param>
    private static void WriteReference(ReadOnlySpan<byte> sample, Span<byte> result)
    {
        const double LightnessScale = (double)LRange / byte.MaxValue;
        const double RedGreenScale = (double)ARange / byte.MaxValue / 500.0;
        const double BlueYellowScale = (double)BRange / byte.MaxValue / 200.0;
        const double Offset = 16;
        const double Slope = 116;
        const double WhiteX = 0.96422;
        const double WhiteZ = 0.82521;
        const double XRed = 3.1337;
        const double YRed = -1.6173;
        const double ZRed = -0.4907;
        const double XGreen = -0.9785;
        const double YGreen = 1.9162;
        const double ZGreen = 0.0334;
        const double XBlue = 0.0720;
        const double YBlue = -0.2290;
        const double ZBlue = 1.4056;
        var common = ((sample[0] * LightnessScale) + Offset) / Slope;
        var x = WhiteX * InverseCoordinate(common + ((sample[1] - NeutralA) * RedGreenScale));
        var y = InverseCoordinate(common);
        var z = WhiteZ * InverseCoordinate(common - ((sample[B] - NeutralB) * BlueYellowScale));
        result[0] = EncodeSrgb((XRed * x) + (YRed * y) + (ZRed * z));
        result[1] = EncodeSrgb((XGreen * x) + (YGreen * y) + (ZGreen * z));
        result[B] = EncodeSrgb((XBlue * x) + (YBlue * y) + (ZBlue * z));
    }

    /// <summary>Evaluates the inverse CIELab transfer function from its two branches.</summary>
    /// <param name="value">A white-relative coordinate on the Lab curve.</param>
    /// <returns>The relative tristimulus.</returns>
    private static double InverseCoordinate(double value)
    {
        const double Delta = 6.0 / 29.0;
        const double Exponent = 3;
        const double Offset = 4.0 / 29.0;
        return value > Delta ? Math.Pow(value, Exponent) : Exponent * Delta * Delta * (value - Offset);
    }

    /// <summary>Quantizes a linear component with the explicit sRGB transfer equation.</summary>
    /// <param name="value">The linear input.</param>
    /// <returns>The reference display byte.</returns>
    private static byte EncodeSrgb(double value)
    {
        const double Breakpoint = 0.0031308;
        const double Gamma = 1.0 / 2.4;
        const double LinearGain = 12.92;
        const double PowerGain = 1.055;
        const double Offset = 0.055;
        var encoded = value <= Breakpoint ? value * LinearGain : (PowerGain * Math.Pow(value, Gamma)) - Offset;
        return (byte)Math.Round(Math.Clamp(encoded, 0, 1) * byte.MaxValue);
    }
}
