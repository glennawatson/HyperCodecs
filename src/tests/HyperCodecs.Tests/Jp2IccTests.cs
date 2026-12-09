// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Icc;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks ICC colour conversion through the normal JP2 decoder entry point.</summary>
public sealed class Jp2IccTests
{
    /// <summary>The RGB ICC v4 fixture using parametric transfer curves.</summary>
    private const string RedGreenBlueV4 = "image-icc-srgb-v4.icc";

    /// <summary>The offset of the ICC profile connection space signature.</summary>
    private const int ProfileConnectionSpaceOffset = 20;

    /// <summary>The offset of blue in a packed RGBA pixel.</summary>
    private const int BlueOffset = 2;

    /// <summary>The known level shift for the empty opacity component.</summary>
    private const byte HalfOpacity = 128;

    /// <summary>Checks sampled and parametric sRGB profiles and a profile with different matrix primaries.</summary>
    /// <param name="name">The released profile fixture.</param>
    /// <param name="swapped">Whether the matrix should produce swapped red and blue.</param>
    /// <param name="token">Cancels loading and decoding.</param>
    /// <returns>A task that completes after comparing all output pixels.</returns>
    [Test]
    [Arguments(Jp2IccInput.RedGreenBlueProfile, false)]
    [Arguments(RedGreenBlueV4, false)]
    [Arguments(Jp2IccInput.RedGreenBlueProfile, true)]
    public async Task Decode_AppliesTheIccMatrixAndTransferCurves(string name, bool swapped, CancellationToken token)
    {
        var source = await FixtureAsync(Jp2IccInput.RedGreenBlue, token);
        var profile = await FixtureAsync(name, token);
        if (swapped)
        {
            Jp2IccInput.SwapColorants(profile);
        }

        var reference = ImageDecoders.Load(source, token);
        var decoded = ImageDecoders.Load(Jp2IccInput.Embed(source, profile, token), token);
        await Assert.That(decoded.Size).IsEqualTo(reference.Size);
        await Assert.That(MatchesRedGreenBlue(reference.Pixels.Span, decoded.Pixels.Span, swapped)).IsTrue();
    }

    /// <summary>Applies the ICC transform after palette expansion rather than to the index byte.</summary>
    /// <param name="token">Cancels loading and decoding.</param>
    /// <returns>A task that completes after comparing the palette output.</returns>
    [Test]
    public async Task Decode_AppliesRestrictedIccAfterPaletteMapping(CancellationToken token)
    {
        var raw = await FixtureAsync(Jp2IccInput.Gray, token);
        var profile = await FixtureAsync(Jp2IccInput.RedGreenBlueProfile, token);
        Jp2IccInput.SwapColorants(profile);
        var reference = ImageDecoders.Load(Jp2PaletteInput.BuildRedGreenBlue(raw), token);
        var colors = Jp2IccInput.ColorSpecification(profile);
        var palette = Jp2PaletteInput.BuildBytePalette(byte.MaxValue + 1);
        var encoded = Jp2PaletteInput.WrapColor(raw, colors, palette, Jp2PaletteInput.IndexedRedGreenBlue, []);
        var decoded = ImageDecoders.Load(encoded, token);
        await Assert.That(MatchesRedGreenBlue(reference.Pixels.Span, decoded.Pixels.Span, true)).IsTrue();
    }

    /// <summary>Recovers optional unassociated grayscale before applying the nonlinear destination curve.</summary>
    /// <param name="premultiplied">Whether the stored grayscale is associated with opacity.</param>
    /// <param name="token">Cancels loading and decoding.</param>
    /// <returns>A task that completes after checking the exact gray colour and unchanged opacity.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_LinearGrayConvertsToSrgbBeforeQuantization(bool premultiplied, CancellationToken token)
    {
        var raw = await FixtureAsync(Jp2IccInput.Gray, token);
        var profile = await FixtureAsync(Jp2IccInput.GrayProfile, token);
        Jp2IccInput.UseLinearGray(profile);
        var reference = ImageDecoders.Load(raw, token);
        var source = premultiplied ? WithPremultipliedGray(raw, profile, token) : Jp2IccInput.Embed(raw, profile, token);
        var render = ImageDecoders.Load(source, token);
        await Assert.That(MatchesGray(reference.Pixels.Span, render.Pixels.Span, premultiplied ? HalfOpacity : byte.MaxValue)).IsTrue();
    }

    /// <summary>Converts a dark 16-bit code that would become black if narrowed before applying the ICC curve.</summary>
    /// <param name="jpx">Whether the profile is in a JPX Any ICC box.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact display pixel comparison.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_SixteenBitDeviceSamples_KeepsPrecisionThroughIcc(bool jpx, CancellationToken token)
    {
        var profile = await FixtureAsync(Jp2IccInput.GrayProfile, token);
        Jp2IccInput.UseLinearGray(profile);
        var source = new ArrayBufferWriter<byte>();
        ReadOnlySpan<byte> samples = [0, 0x20, 0x80, 0];
        var layout = new Jpeg2000PackedLayout(new(sizeof(ushort), 1), 1, Jpeg2000SamplePrecision.WordBits);
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Automatic, Jpeg2000AlphaAssociation.None, profile);
        if (jpx)
        {
            Jpeg2000Encoder.EncodePackedJpx(samples, layout, Jpeg2000EncodingOptions.Default, file, source, token);
        }
        else
        {
            Jpeg2000Encoder.EncodePackedJp2(samples, layout, Jpeg2000EncodingOptions.Default, file, source, token);
        }

        var result = ImageDecoders.Load(source.WrittenMemory, token);
        await Assert.That(result.Pixels.Span.SequenceEqual<byte>([0x02, 0x02, 0x02, byte.MaxValue, 0xBC, 0xBC, 0xBC, byte.MaxValue])).IsTrue();
    }

    /// <summary>Preserves alpha and converts fractional device RGB after undoing premultiplication.</summary>
    /// <param name="token">Cancels reading the profile or converting pixels.</param>
    /// <returns>A task that completes after checking the opaque, partial and transparent cases.</returns>
    [Test]
    public async Task Convert_AssociatedRedGreenBlueRecoversColourBeforeApplyingTheProfile(CancellationToken token)
    {
        const int Width = 3;
        var bytes = await FixtureAsync(RedGreenBlueV4, token);
        var transform = IccMatrixTransform.Read(IccProfile.Read(bytes, token), token);
        byte[] associated = [0x30, 0x40, 0x20, 0x80, 0x12, 0x56, 0x94, 0xFF, 0x10, 0x20, 0x30, 0];
        byte[] straight = [0x60, 0x80, 0x40, 0x80, 0x12, 0x56, 0x94, 0xFF, 0, 0, 0, 0];
        IccSrgb.Apply(transform, associated, Width, true, token);
        await Assert.That(MatchesRedGreenBlue(straight, associated, false)).IsTrue();
    }

    /// <summary>Rejects palette colour that would otherwise be quantized before ICC conversion.</summary>
    /// <param name="token">Cancels loading and validation.</param>
    /// <returns>A task that completes when the unsupported precision is rejected.</returns>
    [Test]
    public async Task Decode_RejectsAnIccPaletteWithNonByteDeviceColours(CancellationToken token)
    {
        var raw = await FixtureAsync(Jp2IccInput.Gray, token);
        var profile = await FixtureAsync(Jp2IccInput.GrayProfile, token);
        ReadOnlySpan<byte> palette = [0, 1, 1, 0, 1];
        ReadOnlySpan<byte> mapping = [0, 0, 1, 0];
        var encoded = Jp2PaletteInput.WrapColor(raw, Jp2IccInput.ColorSpecification(profile), palette, mapping, []);
        await Assert.That(() => ImageDecoders.Load(encoded, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects an ICC Lab PCS in a restricted JP2 COLR box.</summary>
    /// <param name="token">Cancels loading and decoding.</param>
    /// <returns>A task that completes when JP2 rejects the illegal connection space.</returns>
    [Test]
    public async Task Decode_RejectsAnIccLabConnectionSpace(CancellationToken token)
    {
        var raw = await FixtureAsync(Jp2IccInput.Gray, token);
        var profile = await FixtureAsync(Jp2IccInput.GrayProfile, token);
        "Lab "u8.CopyTo(profile.AsSpan(ProfileConnectionSpaceOffset));
        var encoded = Jp2IccInput.Embed(raw, profile, token);
        await Assert.That(() => ImageDecoders.Load(encoded, token)).Throws<InvalidDataException>();
    }

    /// <summary>Mutates COLR and ICC headers while guarding the output raster.</summary>
    /// <param name="token">Cancels loading and checking mutations.</param>
    /// <returns>A task that completes after the CsCheck trials.</returns>
    [Test]
    public async Task Decode_MutatedProfileDoesNotCrossTheDestination(CancellationToken token)
    {
        const int Trials = 180;
        var raw = await FixtureAsync(Jp2IccInput.Gray, token);
        var profile = await FixtureAsync(Jp2IccInput.GrayProfile, token);
        var encoded = Jp2IccInput.Embed(raw, profile, token);
        var begin = encoded.AsSpan().IndexOf("colr"u8) + sizeof(uint);
        Jpeg2000HeaderMutations.Check(encoded, Gen.Int[begin, begin + Jp2IccInput.ColorSpecification(profile).Length - 1], Trials, token);
    }

    /// <summary>Checks the table-assisted quantizer against the direct IEC transfer equation.</summary>
    /// <param name="token">Cancels the checks.</param>
    /// <returns>A task that completes after comparing a dense, evenly spaced sweep.</returns>
    [Test]
    public async Task Encode_SrgbQuantizationMatchesTheAnalyticCurve(CancellationToken token)
    {
        const int Steps = 1 << 18;
        var matches = true;
        for (var index = -1; index <= Steps + 1; index++)
        {
            token.ThrowIfCancellationRequested();
            var value = (double)index / Steps;
            matches &= IccSrgbTransfer.Encode(value) == AnalyticSrgb(value);
        }

        await Assert.That(matches).IsTrue();
    }

    /// <summary>Replaces the colour specification of a grayscale-alpha fixture without changing either component.</summary>
    /// <param name="raw">The grayscale codestream.</param>
    /// <param name="profile">The ICC device profile.</param>
    /// <param name="token">Cancels reading the fixture structure.</param>
    /// <returns>The premultiplied grayscale image with restricted ICC.</returns>
    private static byte[] WithPremultipliedGray(ReadOnlySpan<byte> raw, ReadOnlySpan<byte> profile, CancellationToken token)
    {
        var carrier = Jp2OpacityInput.BuildGray(raw, false, true, token);
        var codestream = Jp2Boxes.GetCodestream(carrier, token);
        ReadOnlySpan<byte> definition = [0, 0x02, 0, 0, 0, 0x02, 0, 0, 0, 1, 0, 0, 0, 1];
        return Jp2PaletteInput.WrapColor(codestream, Jp2IccInput.ColorSpecification(profile), [], [], definition);
    }

    /// <summary>Compares direct RGB or reversed primaries, allowing ICC matrix quantization error.</summary>
    /// <param name="reference">The input with standard sRGB colours.</param>
    /// <param name="result">The converted output.</param>
    /// <param name="swapped">Whether red and blue should be exchanged.</param>
    /// <returns>Whether every sample is within one code and opacity is identical.</returns>
    private static bool MatchesRedGreenBlue(ReadOnlySpan<byte> reference, ReadOnlySpan<byte> result, bool swapped)
    {
        var red = swapped ? BlueOffset : 0;
        var blue = swapped ? 0 : BlueOffset;
        for (var offset = 0; offset < reference.Length; offset += ImageSize.PixelBytes)
        {
            if (Math.Abs(reference[offset + red] - result[offset]) > 1 || Math.Abs(reference[offset + 1] - result[offset + 1]) > 1
                || Math.Abs(reference[offset + blue] - result[offset + BlueOffset]) > 1 || reference[offset + ImageSize.PixelBytes - 1] != result[offset + ImageSize.PixelBytes - 1])
            {
                return false;
            }
        }

        return result.Length == reference.Length;
    }

    /// <summary>Checks the reference conversion of a known linear gray raster.</summary>
    /// <param name="reference">The original grayscale codes.</param>
    /// <param name="result">The converted pixels.</param>
    /// <param name="alpha">The opacity already applied to the reference samples.</param>
    /// <returns>Whether every pixel matches the independent arithmetic.</returns>
    private static bool MatchesGray(ReadOnlySpan<byte> reference, ReadOnlySpan<byte> result, byte alpha)
    {
        for (var offset = 0; offset < reference.Length; offset += ImageSize.PixelBytes)
        {
            var gray = AnalyticSrgb((double)reference[offset] / alpha);
            if (!result.Slice(offset, ImageSize.PixelBytes).SequenceEqual([gray, gray, gray, alpha]))
            {
                return false;
            }
        }

        return result.Length == reference.Length;
    }

    /// <summary>Computes the scalar sRGB reference directly from the IEC equation.</summary>
    /// <param name="value">The input in linear light.</param>
    /// <returns>The rounded sRGB sample.</returns>
    private static byte AnalyticSrgb(double value)
    {
        const double Cutoff = 0.0031308;
        const double Slope = 12.92;
        const double Scale = 1.055;
        const double Offset = 0.055;
        const double Gamma = 2.4;
        var linear = Math.Clamp(value, 0, 1);
        var encoded = linear <= Cutoff ? Slope * linear : (Scale * Math.Pow(linear, 1 / Gamma)) - Offset;
        return (byte)Math.Round(encoded * byte.MaxValue);
    }

    /// <summary>Reads a released image or profile fixture.</summary>
    /// <param name="name">The fixture name.</param>
    /// <param name="token">Cancels reading bytes.</param>
    /// <returns>The fixture bytes.</returns>
    private static Task<byte[]> FixtureAsync(string name, CancellationToken token) => File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", name), token);
}
