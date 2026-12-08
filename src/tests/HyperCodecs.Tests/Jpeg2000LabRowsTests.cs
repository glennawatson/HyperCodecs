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
    /// <summary>The offset of the first component record from the SIZ marker.</summary>
    private const int SizeComponentsOffset = 40;

    /// <summary>The size of one SIZ component record.</summary>
    private const int SizeComponentBytes = 3;

    /// <summary>The SIZ descriptor of a signed eight-bit component.</summary>
    private const byte SignedByte = 0x87;

    /// <summary>The index of the b* channel in a direct CIELab image.</summary>
    private const int BlueOffset = PackedRedGreenBlueSamples.PixelBytes - 1;

    /// <summary>The default unsigned encoding of a* = 0 at eight bits.</summary>
    private const byte NeutralGreenRed = 128;

    /// <summary>The default unsigned encoding of b* = 0 at eight bits.</summary>
    private const byte NeutralBlueYellow = 96;

    /// <summary>The source luminance value used for a mid-grey.</summary>
    private const byte MidLightness = 128;

    /// <summary>The default physical range of L*.</summary>
    private const uint LightnessRange = 100;

    /// <summary>The default physical range of a*.</summary>
    private const uint GreenRedRange = 170;

    /// <summary>The default physical range of b*.</summary>
    private const uint BlueYellowRange = 200;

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
    public async Task CopyLabRowAsRedGreenBlue_DefaultParameters_PreserveNeutrals(CancellationToken token)
    {
        const byte Grey = 119;
        var file = Encode(
            [0, NeutralGreenRed, NeutralBlueYellow, byte.MaxValue, NeutralGreenRed, NeutralBlueYellow, MidLightness, NeutralGreenRed, NeutralBlueYellow],
            PackedRedGreenBlueSamples.PixelBytes,
            null,
            token);
        var result = new byte[PackedRedGreenBlueSamples.PixelBytes * PackedRedGreenBlueSamples.PixelBytes];
        Convert(file, default, result, [], premultiplied: false, token);
        await Assert.That(result.AsSpan().SequenceEqual<byte>([0, 0, 0, byte.MaxValue, byte.MaxValue, byte.MaxValue, Grey, Grey, Grey])).IsTrue();

        var redGreenBlueAlpha = new byte[PackedRedGreenBlueSamples.PixelBytes * ImageSize.PixelBytes];
        var size = ImageDecoders.Decode(file, redGreenBlueAlpha, token);
        await Assert.That(size).IsEqualTo(new(PackedRedGreenBlueSamples.PixelBytes, 1));
        byte[] expected = [0, 0, 0, byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue, Grey, Grey, Grey, byte.MaxValue];
        await Assert.That(redGreenBlueAlpha.AsSpan().SequenceEqual(expected)).IsTrue();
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
    public async Task CopyLabRowAsRedGreenBlue_ExplicitIlluminant_AdaptsSourceWhite(uint illuminant, CancellationToken token)
    {
        var file = Encode([byte.MaxValue, NeutralGreenRed, NeutralBlueYellow], PackedRedGreenBlueSamples.PixelBytes, StandardParameters(illuminant), token);
        var result = new byte[PackedRedGreenBlueSamples.PixelBytes];
        Convert(file, default, result, [], premultiplied: false, token);
        await Assert.That(result.AsSpan().IndexOfAnyExcept(byte.MaxValue)).IsEqualTo(-1);
    }

    /// <summary>Checks a colour-temperature declaration with no chromaticity and with an explicit white.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CopyLabRowAsRedGreenBlue_Temperature_UsesExplicitWhite(CancellationToken token)
    {
        const double D75X = 0.94972;
        const double D75Z = 1.22638;
        var file = Encode([byte.MaxValue, NeutralGreenRed, NeutralBlueYellow], PackedRedGreenBlueSamples.PixelBytes, StandardParameters(Temperature), token);
        var result = new byte[PackedRedGreenBlueSamples.PixelBytes];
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
    public async Task CopyLabRowAsRedGreenBlue_AssociatedAlpha_RecoversBeforeApplyingOffsets(int width, CancellationToken token)
    {
        const byte Partial = 85;
        const byte AlphaSentinel = 7;
        const int RedGreenOffset = 120;
        const int InverseAlpha = 3;
        var parameters = StandardParameters(D50) with { A = new(GreenRedRange, RedGreenOffset) };
        var packed = new byte[width * ImageSize.PixelBytes];
        ReadOnlySpan<byte> associated = [Partial, RedGreenOffset / InverseAlpha, NeutralBlueYellow / InverseAlpha, Partial];
        associated.CopyTo(packed);
        associated.CopyTo(packed.AsSpan(packed.Length - ImageSize.PixelBytes));
        var file = Encode(packed, ImageSize.PixelBytes, parameters, token);
        var result = new byte[PackedRedGreenBlueSamples.PixelBytes * width];
        var expected = new byte[result.Length];
        expected.AsSpan(0, PackedRedGreenBlueSamples.PixelBytes).Fill(byte.MaxValue);
        expected.AsSpan(expected.Length - PackedRedGreenBlueSamples.PixelBytes).Fill(byte.MaxValue);
        var opacity = new byte[width + 1];
        var expectedOpacity = new byte[width + 1];
        opacity[^1] = AlphaSentinel;
        expectedOpacity[0] = Partial;
        expectedOpacity[width - 1] = Partial;
        expectedOpacity[^1] = AlphaSentinel;
        Convert(file, default, result, opacity, premultiplied: true, token);
        await Assert.That(result.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(opacity.AsSpan().SequenceEqual(expectedOpacity)).IsTrue();

        var redGreenBlueAlpha = new byte[packed.Length];
        _ = ImageDecoders.Decode(file, redGreenBlueAlpha, token);
        for (var x = 0; x < width; x++)
        {
            var index = x * ImageSize.PixelBytes;
            await Assert.That(redGreenBlueAlpha.AsSpan(
                index,
                PackedRedGreenBlueSamples.PixelBytes).SequenceEqual(expected.AsSpan(x * PackedRedGreenBlueSamples.PixelBytes, PackedRedGreenBlueSamples.PixelBytes))).IsTrue();
            await Assert.That(redGreenBlueAlpha[index + PackedRedGreenBlueSamples.PixelBytes]).IsEqualTo(expectedOpacity[x]);
        }
    }

    /// <summary>Checks equation M-18's nominal signed maximum and offset scale without byte normalization.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CopyLabRowAsRedGreenBlue_SignedOpponentComponents_UsesSignedOffsets(CancellationToken token)
    {
        const int SignedGreenRed = 27;
        const int SignedBlueYellow = -19;
        const int GreenRedOffset = 54;
        const int BlueYellowOffset = 0;
        const int SignedMaximum = 127;
        const int ExpectedLight = 119;
        var planes = new Jpeg2000ComponentPlane[]
        {
            new(new(1, 1), 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)),
            new(new(1, 1), 1, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, true)),
            new(new(1, 1), BlueOffset, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, true)),
        };
        var parameters = new Jpeg2000CieLabParameters(new(LightnessRange, 0), new(GreenRedRange, GreenRedOffset), new(0, BlueYellowOffset), D50);
        var writer = new ArrayBufferWriter<byte>();
        var options = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CieLab, default, default) { CieLabParameters = parameters };
        Jpeg2000Encoder.EncodePlanarJpx([MidLightness, SignedGreenRed, SignedBlueYellow], new(1, 1), planes, Jpeg2000EncodingOptions.Default, options, writer, token);
        var result = new byte[PackedRedGreenBlueSamples.PixelBytes];
        Convert(writer.WrittenSpan, default, result, [], premultiplied: false, token);
        await Assert.That(result.AsSpan().SequenceEqual<byte>([ExpectedLight, ExpectedLight, ExpectedLight])).IsTrue();

        var decoded = Jpeg2000Decoder.GetFileMetadata(writer.WrittenSpan, token);
        await Assert.That(decoded.GetChannelPrecision(1).Maximum - decoded.GetChannelPrecision(1).Midpoint).IsEqualTo(SignedMaximum);
    }

    /// <summary>Checks generated rows against an independent analytic Lab to sRGB calculation.</summary>
    /// <param name="token">Cancels the test.</param>
    [Test]
    public void CopyLabRowAsRedGreenBlue_GeneratedNativeCodes_MatchReference(CancellationToken token)
    {
        const int Width = 37;
        const int Cases = 125;
        Gen.Byte.Array[Width * PackedRedGreenBlueSamples.PixelBytes].Sample(bytes => MatchesReference(bytes, token), iter: Cases, threads: 1);
    }

    /// <summary>Rejects reference whites whose Bradford cone responses cannot be inverted.</summary>
    /// <param name="x">The X coordinate.</param>
    /// <param name="z">The Z coordinate.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(1e-3, 10.0)]
    [Arguments(1.0, double.MaxValue)]
    public async Task CopyLabRowAsRedGreenBlue_UnstableConeResponse_Throws(double x, double z, CancellationToken token)
    {
        var file = Encode([byte.MaxValue, NeutralGreenRed, NeutralBlueYellow], PackedRedGreenBlueSamples.PixelBytes, StandardParameters(Temperature), token);
        var result = new byte[PackedRedGreenBlueSamples.PixelBytes];

        await Assert.That(() => Convert(file, new IccXyz(x, 1, z), result, [], premultiplied: false, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects a one-bit signed channel that has no positive nominal maximum.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CopyLabRowAsRedGreenBlue_OneBitSignedChannel_Throws(CancellationToken token)
    {
        var planes = new Jpeg2000ComponentPlane[]
        {
            new(new(1, 1), 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)),
            new(new(1, 1), 1, 0, 0, 1, 1, new(1, true)),
            new(new(1, 1), BlueOffset, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)),
        };
        var writer = new ArrayBufferWriter<byte>();
        var options = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CieLab, default, default);
        Jpeg2000Encoder.EncodePlanarJpx([MidLightness, 0, NeutralBlueYellow], new(1, 1), planes, Jpeg2000EncodingOptions.Default, options, writer, token);
        var file = writer.WrittenSpan.ToArray();
        var result = new byte[PackedRedGreenBlueSamples.PixelBytes];

        await Assert.That(() => Convert(file, default, result, [], premultiplied: false, token)).Throws<InvalidDataException>();
    }

    /// <summary>Converts a Lab image whose second channel has one unsigned bit.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CopyLabRowAsRedGreenBlue_OneBitUnsignedChannel_Converts(CancellationToken token)
    {
        var planes = new Jpeg2000ComponentPlane[]
        {
            new(new(1, 1), 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)),
            new(new(1, 1), 1, 0, 0, 1, 1, new(1, false)),
            new(new(1, 1), BlueOffset, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)),
        };
        var writer = new ArrayBufferWriter<byte>();
        var options = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CieLab, default, default);
        Jpeg2000Encoder.EncodePlanarJpx([MidLightness, 1, NeutralBlueYellow], new(1, 1), planes, Jpeg2000EncodingOptions.Default, options, writer, token);
        var result = new byte[PackedRedGreenBlueSamples.PixelBytes];

        Convert(writer.WrittenSpan.ToArray(), default, result, [], premultiplied: false, token);

        await Assert.That(result.Length).IsEqualTo(PackedRedGreenBlueSamples.PixelBytes);
    }

    /// <summary>Rejects signed opacity samples.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CopyLabRowAsRedGreenBlue_SignedOpacity_Throws(CancellationToken token)
    {
        var planes = new Jpeg2000ComponentPlane[]
        {
            new(new(1, 1), 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)),
            new(new(1, 1), 1, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)),
            new(new(1, 1), BlueOffset, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)),
            new(new(1, 1), ImageSize.PixelBytes - 1, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)),
        };
        var writer = new ArrayBufferWriter<byte>();
        var options = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CieLab, Jpeg2000AlphaAssociation.Premultiplied, default);
        Jpeg2000Encoder.EncodePlanarJpx([MidLightness, NeutralGreenRed, NeutralBlueYellow, 1], new(1, 1), planes, Jpeg2000EncodingOptions.Default, options, writer, token);
        var file = writer.WrittenSpan.ToArray();
        file[file.AsSpan().IndexOf<byte>([0xFF, 0x51]) + SizeComponentsOffset + ((ImageSize.PixelBytes - 1) * SizeComponentBytes)] = SignedByte;
        var result = new byte[PackedRedGreenBlueSamples.PixelBytes];

        await Assert.That(() => Convert(file, default, result, new byte[1], premultiplied: true, token)).Throws<InvalidDataException>().WithMessageContaining("opacity");
    }

    /// <summary>Writes black for fully transparent associated pixels, including those after the vector groups.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CopyLabRowAsRedGreenBlue_TransparentAssociatedPixels_AreBlack(CancellationToken token)
    {
        const int Width = 7;
        var file = Encode(new byte[Width * ImageSize.PixelBytes], ImageSize.PixelBytes, null, token);
        var result = new byte[PackedRedGreenBlueSamples.PixelBytes * Width];
        result.AsSpan().Fill(byte.MaxValue);

        Convert(file, default, result, new byte[Width], premultiplied: true, token);

        await Assert.That(result.AsSpan().IndexOfAnyExcept<byte>(0)).IsEqualTo(-1);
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
        var information = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        var samples = new int[information.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token);
        var colors = metadata.GetColorSpecifications(token);
        _ = colors.MoveNext();
        var layout = new Jpeg2000CieLabLayout(0, 1, BlueOffset, colors.Current.CieLabParameters) { ReferenceWhite = white };
        var rows = Jpeg2000SampleRows.Create(metadata, information, planes, samples, [], token);
        if (opacity.IsEmpty)
        {
            rows.CopyLabRowAsRedGreenBlue(0, layout, output, token);
            return;
        }

        rows.CopyLabRowAsRedGreenBlue(0, layout, output, ImageSize.PixelBytes - 1, premultiplied, opacity, token);
    }

    /// <summary>Returns the usual eight-bit range/offset values with an explicit white.</summary>
    /// <param name="code">The wire illuminant code.</param>
    /// <returns>The JPX Lab parameters.</returns>
    private static Jpeg2000CieLabParameters StandardParameters(uint code) => new(new(LightnessRange, 0), new(GreenRedRange, NeutralGreenRed), new(BlueYellowRange, NeutralBlueYellow), code);

    /// <summary>Checks a generated JPX row against a scalar reference with the exact transfer curve.</summary>
    /// <param name="samples">The original interleaved Lab codes.</param>
    /// <param name="token">Cancels decoding or encoding.</param>
    /// <returns>Whether every byte is within rounding distance of the reference.</returns>
    private static bool MatchesReference(byte[] samples, CancellationToken token)
    {
        var expected = new byte[samples.Length];
        var result = new byte[samples.Length];
        Convert(Encode(samples, PackedRedGreenBlueSamples.PixelBytes, null, token), default, result, [], premultiplied: false, token);
        for (var x = 0; x < samples.Length; x += PackedRedGreenBlueSamples.PixelBytes)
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
        const double LightnessScale = (double)LightnessRange / byte.MaxValue;
        const double RedGreenScale = (double)GreenRedRange / byte.MaxValue / 500.0;
        const double BlueYellowScale = (double)BlueYellowRange / byte.MaxValue / 200.0;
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
        var x = WhiteX * InverseCoordinate(common + ((sample[1] - NeutralGreenRed) * RedGreenScale));
        var y = InverseCoordinate(common);
        var z = WhiteZ * InverseCoordinate(common - ((sample[BlueOffset] - NeutralBlueYellow) * BlueYellowScale));
        result[0] = EncodeSrgb((XRed * x) + (YRed * y) + (ZRed * z));
        result[1] = EncodeSrgb((XGreen * x) + (YGreen * y) + (ZGreen * z));
        result[BlueOffset] = EncodeSrgb((XBlue * x) + (YBlue * y) + (ZBlue * z));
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
