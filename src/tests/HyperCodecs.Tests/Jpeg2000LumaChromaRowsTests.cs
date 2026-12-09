// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the native-precision sYCC and e-sYCC paths and the JP2 image registry.</summary>
public sealed class Jpeg2000LumaChromaRowsTests
{
    /// <summary>The third YCC channel index.</summary>
    private const int RedChroma = Jpeg2000Header.ColorComponents - 1;

    /// <summary>The fourth component carrying opacity in generated fixtures.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>The neutral unsigned eight-bit chroma code.</summary>
    private const int Neutral = 128;

    /// <summary>Converts the same native sample under two standards with different chroma gain.</summary>
    /// <param name="space">The colour declaration carried by the JPX wrapper.</param>
    /// <param name="red">The expected RGB red byte.</param>
    /// <param name="green">The expected RGB green byte.</param>
    /// <param name="blue">The expected RGB blue byte.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000ColorSpace.Sycc, 145, 73, 121)]
    [Arguments(Jpeg2000ColorSpace.ExtendedSycc, 190, 46, 143)]
    public async Task Decode_JpxEnumeration_AppliesItsMatrixToRowsAndRaster(Jpeg2000ColorSpace space, byte red, byte green, byte blue, CancellationToken token)
    {
        const int Width = 5;
        var size = new ImageSize(Width, 1);
        var file = EncodePackedLumaChroma(size, space, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(file, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.ColorComponents];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        Span<int> samples = stackalloc int[Width * Jpeg2000Header.ColorComponents];
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token);
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, samples, [], token);
        var declarations = metadata.GetColorSpecifications(token);
        var tagged = declarations.MoveNext() && declarations.Current.EnumeratedColorSpace == (uint)space;
        Span<byte> destination = stackalloc byte[(Width * PackedRedGreenBlueSamples.PixelBytes) + 1];
        destination[^1] = 1;
        rows.CopyLumaChromaRowAsRedGreenBlue(0, new(space, 0, 1, RedChroma), destination, token);
        var matches = UniformRedGreenBlue(destination[..^1], [red, green, blue]) && destination[^1] == 1;
        await Assert.That(tagged && matches).IsTrue();

        var image = ImageDecoders.Load(file, token);
        await Assert.That(image.Size == size && UniformRedGreenBlue(image.Pixels.Span, [red, green, blue, byte.MaxValue])).IsTrue();
    }

    /// <summary>Checks signed colour precedence, layer overrides and straight OPCT alpha.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task tracking the reference pixel comparison.</returns>
    [Test]
    public async Task Decode_JpxLayer_UsesHighestSupportedPrecedenceAndOpacity(CancellationToken token)
    {
        var file = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx(
            [0x64, 0x8C, 0xA0, 0x7E],
            new(new(1, 1), ImageSize.PixelBytes, Jpeg2000SamplePrecision.ByteBits),
            Jpeg2000EncodingOptions.Default,
            new(Jpeg2000ColorSpace.Srgb, Jpeg2000AlphaAssociation.Straight, default),
            file,
            token);
        var source = Jpeg2000Decoder.GetFileMetadata(file.WrittenSpan, token).Codestream;
        var defaults = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, [1, 0x7F, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.Srgb]);
        var colors = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(colors, "colr"u8, [1, 0, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.CyanMagentaYellowBlack]);
        Jp2OpacityInput.WriteBox(colors, "colr"u8, [1, 0xFE, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.Srgb]);
        Jp2OpacityInput.WriteBox(colors, "colr"u8, [1, 0xFF, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.ExtendedSycc]);
        var layer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(layer, "cgrp"u8, colors.WrittenSpan);
        Jp2OpacityInput.WriteBox(layer, "opct"u8, [0]);
        var wrapped = JpxMetadataInput.Wrap(source, defaults.WrittenSpan, [], layer.WrittenSpan);

        var image = ImageDecoders.Load(wrapped, token);

        await Assert.That(image.Pixels.Span.SequenceEqual<byte>([0xBE, 0x2E, 0x8F, 0x7E])).IsTrue();
    }

    /// <summary>Checks packed RGBA output for an sYCC JP2, including straight alpha and a vector tail.</summary>
    /// <param name="masked">Whether the JP2 has an explicit opacity channel.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_SyccJp2_ConvertsToStraightRedGreenBlueAlpha(bool masked, CancellationToken token)
    {
        const int Width = 5;
        const int Luma = 16;
        const byte NonOpaque = 70;
        var size = new ImageSize(Width, 1);
        var components = masked ? ImageSize.PixelBytes : Jpeg2000Header.ColorComponents;
        var input = new byte[Width * components];
        FillPixels(input, components, Luma, Neutral, Neutral, NonOpaque);
        var association = masked ? Jpeg2000AlphaAssociation.Straight : Jpeg2000AlphaAssociation.None;
        var file = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJp2(
            input,
            new(size, components, Jpeg2000SamplePrecision.ByteBits),
            Jpeg2000EncodingOptions.Default,
            new(Jpeg2000ColorSpace.Sycc, association, default),
            file,
            token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = ImageDecoders.Decode(file.WrittenMemory, output, token);
        ReadOnlySpan<byte> expected = [Luma, Luma, Luma, masked ? NonOpaque : byte.MaxValue];
        await Assert.That(decoded == size && UniformRedGreenBlue(output, expected)).IsTrue();
    }

    /// <summary>Removes opacity before centering unsigned chroma and keeps fully transparent associated colour black.</summary>
    /// <param name="width">The row width, covering both scalar-only and SIMD with tail cases.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(3)]
    [Arguments(5)]
    public async Task CopyLumaChromaRowAsRedGreenBlue_AssociatedOpacity_UnmultipliesTheOriginalCodes(int width, CancellationToken token)
    {
        const int Endpoints = 2;
        var input = new ArrayBufferWriter<byte>();
        var size = new ImageSize(width, 1);
        var packed = new byte[size.RedGreenBlueAlphaByteCount];
        ReadOnlySpan<byte> sample = [0x22, 0x2B, 0x2B, 0x55];
        sample.CopyTo(packed);
        sample.CopyTo(packed.AsSpan(packed.Length - ImageSize.PixelBytes));
        Jpeg2000Encoder.EncodePackedJpx(
            packed,
            new(size, ImageSize.PixelBytes, Jpeg2000SamplePrecision.ByteBits),
            Jpeg2000EncodingOptions.Default,
            new(Jpeg2000ColorSpace.ExtendedSycc, Jpeg2000AlphaAssociation.Premultiplied, default),
            input,
            token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(input.WrittenSpan, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[ImageSize.PixelBytes];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        var native = new int[size.RedGreenBlueAlphaSampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, native, token);
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, native, [], token);
        var redGreenBlue = new byte[width * PackedRedGreenBlueSamples.PixelBytes];
        var opacity = new byte[width + 1];
        opacity[^1] = 1;
        rows.CopyLumaChromaRowAsRedGreenBlue(0, new(Jpeg2000ColorSpace.ExtendedSycc, 0, 1, RedChroma), redGreenBlue, Alpha, true, opacity, token);
        var matches = redGreenBlue.AsSpan(0, PackedRedGreenBlueSamples.PixelBytes).SequenceEqual<byte>([0x69, 0x64, 0x6A])
            && redGreenBlue.AsSpan(redGreenBlue.Length - PackedRedGreenBlueSamples.PixelBytes).SequenceEqual<byte>([0x69, 0x64, 0x6A])
            && redGreenBlue.AsSpan(
                PackedRedGreenBlueSamples.PixelBytes,
                redGreenBlue.Length - (PackedRedGreenBlueSamples.PixelBytes + PackedRedGreenBlueSamples.PixelBytes)).IndexOfAnyExcept((byte)0) < 0;
        var mask = opacity[0] == 0x55 && opacity[^Endpoints] == 0x55 && opacity[^1] == 1 && opacity.AsSpan(1, width - Endpoints).IndexOfAnyExcept((byte)0) < 0;
        await Assert.That(matches && mask).IsTrue();
    }

    /// <summary>Compares random mixed-depth sYCC and e-sYCC rows against the double-precision standard equations.</summary>
    /// <param name="token">Cancels generated cases.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyLumaChromaRowAsRedGreenBlue_GeneratedMixedDepths_MatchesTheReference(CancellationToken token)
    {
        const int MaximumWidth = 35;
        const int Cases = 400;
        var descriptor = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false);
        var source = JpxMetadataInput.Codestream([descriptor, descriptor, descriptor], token);
        var cases = Gen.Select(
            Gen.Int[1, MaximumWidth],
            Gen.Int[Jpeg2000SamplePrecision.ByteBits, Jpeg2000SamplePrecision.MaximumNativeBits].Array[Jpeg2000Header.ColorComponents],
            Gen.Int[0, ushort.MaxValue].Array[MaximumWidth * Jpeg2000Header.ColorComponents],
            Gen.Bool,
            static (width, depths, samples, extended) => new VectorInput(width, depths, samples, extended));
        cases.Sample(input => MatchesReference(source, input, token), iter: Cases, threads: 1);
        await Assert.That(source.Length).IsGreaterThan(0);
    }

    /// <summary>Reads native samples on either side of a subsampled grid boundary.</summary>
    /// <param name="coarse">The plane using half-resolution sampling.</param>
    /// <param name="aligned">Whether adjacent output pairs align to the subsampled samples.</param>
    /// <param name="step">The spacing of the coarse plane.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false, 0x2)]
    [Arguments(1, false, 0x2)]
    [Arguments(2, false, 0x2)]
    [Arguments(1, true, 0x2)]
    [Arguments(1, true, 0x4)]
    [Arguments(1, false, 0x4)]
    public async Task CopyLumaChromaRowAsRedGreenBlue_SubsampledPlane_ResamplesBeforeConversion(int coarse, bool aligned, int step, CancellationToken token)
    {
        const int Width = 5;
        var depth = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false);
        var size = new ImageSize(Width, 1);
        var raw = JpxMetadataInput.Codestream([depth, depth, depth], token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(raw, token);
        var planes = new Jpeg2000ComponentPlane[Jpeg2000Header.ColorComponents];
        var samples = new int[Width * planes.Length];
        var start = aligned ? 0U : 1U;
        InitializeSampledPlanes(coarse, start, step, depth, planes, samples);
        var rows = Jpeg2000SampleRows.Create(metadata, new(size, planes.Length, samples.Length, start, 0), planes, samples, [], token);
        var redGreenBlue = new byte[Width * PackedRedGreenBlueSamples.PixelBytes];
        rows.CopyLumaChromaRowAsRedGreenBlue(0, new(Jpeg2000ColorSpace.Sycc, 0, 1, RedChroma), redGreenBlue, token);
        var matches = CheckSampledPixels(redGreenBlue, samples, coarse, Width, step, (int)start);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Encodes the same YCC colour in every pixel of an original JPX fixture.</summary>
    /// <param name="size">The fixture dimensions.</param>
    /// <param name="space">The wrapped enumerated colour.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The JPX file.</returns>
    private static byte[] EncodePackedLumaChroma(ImageSize size, Jpeg2000ColorSpace space, CancellationToken token)
    {
        const int Luma = 100;
        const int ChromaBlue = 140;
        const int ChromaRed = 160;
        var input = new byte[size.Width * PackedRedGreenBlueSamples.PixelBytes];
        FillPixels(input, PackedRedGreenBlueSamples.PixelBytes, Luma, ChromaBlue, ChromaRed, 0);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx(
            input,
            new(size, Jpeg2000Header.ColorComponents, Jpeg2000SamplePrecision.ByteBits),
            Jpeg2000EncodingOptions.Default,
            new(space, default, default),
            writer,
            token);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Fills a packed test row with one known YCC colour and optional opacity.</summary>
    /// <param name="input">The exact test row.</param>
    /// <param name="stride">The number of bytes per pixel.</param>
    /// <param name="luma">The fixed luma code.</param>
    /// <param name="chromaBlue">The fixed blue chroma code.</param>
    /// <param name="chromaRed">The fixed red chroma code.</param>
    /// <param name="opacity">The fixed opacity code, if present.</param>
    private static void FillPixels(Span<byte> input, int stride, byte luma, byte chromaBlue, byte chromaRed, byte opacity)
    {
        while (!input.IsEmpty)
        {
            input[0] = luma;
            input[1] = chromaBlue;
            input[RedChroma] = chromaRed;
            if (stride == ImageSize.PixelBytes)
            {
                input[Alpha] = opacity;
            }

            input = input[stride..];
        }
    }

    /// <summary>Checks that identical native pixels decode to the same complete output pixel.</summary>
    /// <param name="row">The packed row to check.</param>
    /// <param name="expected">The expected byte sequence for one pixel.</param>
    /// <returns>Whether every pixel matches.</returns>
    private static bool UniformRedGreenBlue(ReadOnlySpan<byte> row, ReadOnlySpan<byte> expected)
    {
        while (!row.IsEmpty)
        {
            if (!row[..expected.Length].SequenceEqual(expected))
            {
                return false;
            }

            row = row[expected.Length..];
        }

        return true;
    }

    /// <summary>Tests random representable codes using one consistent packed layout and varying component depths.</summary>
    /// <param name="raw">The original raw header providing colour routes.</param>
    /// <param name="input">The generated row width and source of native samples.</param>
    /// <param name="token">Cancels the case.</param>
    /// <returns>Whether all output bytes match the standard equation within one byte.</returns>
    private static bool MatchesReference(byte[] raw, VectorInput input, CancellationToken token)
    {
        var metadata = Jpeg2000Decoder.GetFileMetadata(raw, token);
        var size = new ImageSize(input.Width, 1);
        var planes = new Jpeg2000ComponentPlane[Jpeg2000Header.ColorComponents];
        var native = new int[size.Width * planes.Length];
        for (var channel = 0; channel < planes.Length; channel++)
        {
            var depth = input.Depths[channel];
            var mask = (1 << depth) - 1;
            var start = channel * size.Width;
            planes[channel] = new(size, start, 0, 0, 1, 1, new(depth, false));
            for (var x = 0; x < size.Width; x++)
            {
                native[start + x] = input.Samples[start + x] & mask;
            }
        }

        var rows = Jpeg2000SampleRows.Create(metadata, new(size, planes.Length, native.Length, 0, 0), planes, native, [], token);
        var color = input.Extended ? Jpeg2000ColorSpace.ExtendedSycc : Jpeg2000ColorSpace.Sycc;
        var output = new byte[size.Width * PackedRedGreenBlueSamples.PixelBytes];
        rows.CopyLumaChromaRowAsRedGreenBlue(0, new(color, 0, 1, RedChroma), output, token);
        return CheckReference(output, native, planes, input.Extended);
    }

    /// <summary>Checks the conversion against the original decimal standard coefficients in double precision.</summary>
    /// <param name="output">The actual RGB row.</param>
    /// <param name="native">The exact native code values.</param>
    /// <param name="planes">The precision and layout of each input plane.</param>
    /// <param name="extended">Whether to use the PIMA coefficients.</param>
    /// <returns>Whether every component is within one byte of the reference.</returns>
    private static bool CheckReference(ReadOnlySpan<byte> output, ReadOnlySpan<int> native, ReadOnlySpan<Jpeg2000ComponentPlane> planes, bool extended)
    {
        var wide = planes[0].Precision.Bits > Jpeg2000SamplePrecision.ByteBits || planes[1].Precision.Bits > Jpeg2000SamplePrecision.ByteBits
            || planes[RedChroma].Precision.Bits > Jpeg2000SamplePrecision.ByteBits;
        var width = planes[0].Size.Width;
        Span<byte> expected = stackalloc byte[PackedRedGreenBlueSamples.PixelBytes];
        for (var x = 0; x < width; x++)
        {
            var y = NativeLevel(native[x], planes[0].Precision, false);
            var chromaBlue = NativeLevel(native[width + x], planes[1].Precision, true);
            var chromaRed = NativeLevel(native[(width * RedChroma) + x], planes[RedChroma].Precision, true);
            ReferencePixel(y, chromaBlue, chromaRed, extended ? Jpeg2000ColorSpace.ExtendedSycc : Jpeg2000ColorSpace.Sycc, wide, expected);
            if (!Near(output.Slice(x * PackedRedGreenBlueSamples.PixelBytes, PackedRedGreenBlueSamples.PixelBytes), expected))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Initializes one plane with two samples and each full-resolution plane with a constant.</summary>
    /// <param name="coarse">The channel whose sample grid is reduced.</param>
    /// <param name="start">The shared origin in each coordinate system.</param>
    /// <param name="step">The horizontal spacing of the reduced channel.</param>
    /// <param name="depth">The unsigned sample depth.</param>
    /// <param name="planes">The plane descriptions to populate.</param>
    /// <param name="samples">The native sample storage.</param>
    private static void InitializeSampledPlanes(int coarse, uint start, int step, Jpeg2000SamplePrecision depth, Span<Jpeg2000ComponentPlane> planes, Span<int> samples)
    {
        const int Width = 5;
        for (var channel = 0; channel < planes.Length; channel++)
        {
            var offset = channel * Width;
            planes[channel] = channel == coarse
                ? new(new(1 + ((Width - 1 - (int)start) / step), 1), offset, start, 0, (byte)step, 1, depth)
                : new(new(Width, 1), offset, start, 0, 1, 1, depth);
            samples.Slice(offset, Width).Fill(Neutral);
        }

        samples[(coarse * Width) + 1] = 0;
    }

    /// <summary>Checks phase and edge extension against independently selected native samples.</summary>
    /// <param name="redGreenBlue">The converted row.</param>
    /// <param name="samples">The original sample values.</param>
    /// <param name="coarse">The half-resolution component.</param>
    /// <param name="width">The full-resolution row width.</param>
    /// <param name="step">The spacing of the half-resolution grid.</param>
    /// <param name="start">The shared origin in each coordinate system.</param>
    /// <returns>Whether all converted pixels match their expected sample routes.</returns>
    private static bool CheckSampledPixels(ReadOnlySpan<byte> redGreenBlue, ReadOnlySpan<int> samples, int coarse, int width, int step, int start)
    {
        Span<byte> expected = stackalloc byte[PackedRedGreenBlueSamples.PixelBytes];
        for (var x = 0; x < width; x++)
        {
            var coarserSample = samples[(coarse * width) + Math.Max(0, ((x + start) / step) - start)];
            var y = coarse == 0 ? coarserSample : Neutral;
            var chromaBlue = coarse == 1 ? coarserSample - Neutral : 0;
            var chromaRed = coarse == RedChroma ? coarserSample - Neutral : 0;
            ReferencePixel(y, chromaBlue, chromaRed, Jpeg2000ColorSpace.Sycc, false, expected);
            if (!redGreenBlue.Slice(x * PackedRedGreenBlueSamples.PixelBytes, PackedRedGreenBlueSamples.PixelBytes).SequenceEqual(expected))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Converts a native code to a fractional display code using the standard endpoints.</summary>
    /// <param name="sample">The stored code.</param>
    /// <param name="depth">The component precision.</param>
    /// <param name="chroma">Whether to shift chroma to a zero midpoint.</param>
    /// <returns>The unrounded sample in byte units.</returns>
    private static double NativeLevel(int sample, Jpeg2000SamplePrecision depth, bool chroma) =>
        (sample - (chroma ? depth.Midpoint : 0)) * (double)byte.MaxValue / depth.Maximum;

    /// <summary>Evaluates standard equations with double-precision decimal coefficients.</summary>
    /// <param name="y">Luma in display byte units.</param>
    /// <param name="chromaBlue">Centred blue chroma.</param>
    /// <param name="chromaRed">Centred red chroma.</param>
    /// <param name="space">The selected colour declaration.</param>
    /// <param name="wide">Whether to use F.3′.</param>
    /// <param name="answer">The expected RGB triplet.</param>
    private static void ReferencePixel(double y, double chromaBlue, double chromaRed, Jpeg2000ColorSpace space, bool wide, Span<byte> answer)
    {
        const int ChromaWeights = 2;
        const double PimaRedChromaRed = 2.804;
        const double PimaGreenChromaBlue = -0.6882;
        const double PimaGreenChromaRed = -1.4282;
        const double PimaBlueChromaBlue = 3.544;
        const double PimaBlueChromaRed = 0.0003;
        const double WideRedChromaBlue = 0.000037;
        const double WideRedChromaRed = 1.401988;
        const double WideGreenChromaBlue = -0.344113;
        const double WideGreenChromaRed = -0.714104;
        const double WideBlueChromaBlue = 1.771978;
        const double WideBlueChromaRed = 0.000135;
        const double RedChromaRed = 1.402;
        const double GreenChromaBlue = -0.3441;
        const double GreenChromaRed = -0.7141;
        const double BlueChromaBlue = 1.772;
        ReadOnlySpan<double> coefficients = space switch
        {
            Jpeg2000ColorSpace.ExtendedSycc => [0.0, PimaRedChromaRed, PimaGreenChromaBlue, PimaGreenChromaRed, PimaBlueChromaBlue, PimaBlueChromaRed],
            Jpeg2000ColorSpace.Sycc when wide => [WideRedChromaBlue, WideRedChromaRed, WideGreenChromaBlue, WideGreenChromaRed, WideBlueChromaBlue, WideBlueChromaRed],
            _ => [0.0, RedChromaRed, GreenChromaBlue, GreenChromaRed, BlueChromaBlue, 0.0],
        };
        for (var channel = 0; channel < answer.Length; channel++)
        {
            var row = coefficients[(channel * ChromaWeights)..];
            answer[channel] = Clip(y + (row[0] * chromaBlue) + (row[1] * chromaRed));
        }
    }

    /// <summary>Rounds and clips an independent reference result.</summary>
    /// <param name="value">The unrounded display value.</param>
    /// <returns>The expected display byte.</returns>
    private static byte Clip(double value) => (byte)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, byte.MaxValue);

    /// <summary>Allows at most one byte of quantization difference in a colour triplet.</summary>
    /// <param name="actual">The actual result.</param>
    /// <param name="expected">The double-precision reference.</param>
    /// <returns>Whether all differences are bounded.</returns>
    private static bool Near(ReadOnlySpan<byte> actual, ReadOnlySpan<byte> expected) => Math.Abs(actual[0] - expected[0]) <= 1
        && Math.Abs(actual[1] - expected[1]) <= 1 && Math.Abs(actual[RedChroma] - expected[RedChroma]) <= 1;

    /// <summary>Describes one generated native row.</summary>
    /// <param name="Width">The image width.</param>
    /// <param name="Depths">The individual native channel depths.</param>
    /// <param name="Samples">The unmasked native samples.</param>
    /// <param name="Extended">Whether to apply the extended matrix.</param>
    private sealed record VectorInput(int Width, int[] Depths, int[] Samples, bool Extended);
}
