// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies borrowed raw, JP2 and single-layer JPX presentation metadata.</summary>
public sealed class Jpeg2000FileMetadataTests
{
    /// <summary>Gets the native precision of one signed chroma-key source plane.</summary>
    private const int SignedDepth = 10;

    /// <summary>Uses raw SIZ precision and returns a codestream slice accepted by the planar decoder.</summary>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_RawCodestream_UsesDirectNativeSamples(CancellationToken token)
    {
        var source = JpxMetadataInput.Codestream([new(SignedDepth, true)], token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<int> samples = stackalloc int[1];
        var plan = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token);
        var expected = new ImageSize(1, 1);
        var matches = metadata.Size == expected && plan.Size == expected && samples[0] == 0 && plan.SampleCount == 1
            && metadata.Components == 1 && metadata.Channels == 1 && metadata.GetChannelMapping(0).IsDirect
            && metadata.GetChannelPrecision(0) == new Jpeg2000SamplePrecision(SignedDepth, true);
        var raw = IsRaw(metadata, token);
        metadata.CopyChromaKey([], token);
        await Assert.That(matches).IsTrue();
        await Assert.That(raw).IsTrue();
    }

    /// <summary>Preserves the full signed and unsigned precision of the original JP2 palette and its mixed component mapping.</summary>
    /// <param name="token">Cancels encoding and metadata reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_Jp2Palette_PreservesNativeValues(CancellationToken token)
    {
        const int PaletteColumns = 2;
        const int WideBits = 38;
        const int WidePositiveBits = WideBits - 1;
        const int TwoEntries = 2;
        const int Direct = 2;
        const long UnsignedValue = 0x1234;
        const long NegativeValue = -2;
        var raw = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, false)], token);
        var file = Jp2PaletteInput.Wrap(raw, true, JpxMetadataInput.WidePalette, JpxMetadataInput.MixedMapping, []);
        var metadata = Jpeg2000Decoder.GetFileMetadata(file, token);
        Span<long> samples = stackalloc long[TwoEntries + 1];
        samples[^1] = long.MaxValue;
        metadata.CopyPaletteColumn(0, samples, token);
        ReadOnlySpan<long> signedValues = [NegativeValue, (1L << WidePositiveBits) - 1];
        var signed = samples[..TwoEntries].SequenceEqual(signedValues);
        metadata.CopyPaletteColumn(1, samples, token);
        var unsigned = samples[0] == UnsignedValue && samples[1] == 1 && samples[^1] == long.MaxValue;
        var matches = metadata.GetChannelMapping(0) == new Jpeg2000ChannelMapping(0, 0)
            && metadata.GetChannelMapping(Direct) == new Jpeg2000ChannelMapping(0, -1)
            && metadata.GetPalettePrecision(0) == new Jpeg2000SamplePrecision(WideBits, true)
            && metadata.GetChannelPrecision(1) == new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.WordBits, false)
            && metadata.Components == 1 && metadata.Channels == Jpeg2000Header.ColorComponents
            && metadata.PaletteColumns == PaletteColumns && metadata.PaletteEntries == TwoEntries;
        var redGreenBlue = IsJp2Srgb(metadata, token);
        await Assert.That(signed).IsTrue();
        await Assert.That(unsigned).IsTrue();
        await Assert.That(matches).IsTrue();
        await Assert.That(redGreenBlue).IsTrue();
    }

    /// <summary>Reads the exact CMYK and straight opacity associations from the JPX writer.</summary>
    /// <param name="token">Cancels encoding and metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_PackedCyanMagentaYellowBlackJpx_PreservesOpacityAssociation(CancellationToken token)
    {
        const int Channels = 5;
        var size = new ImageSize(1, 1);
        var destination = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx(
            [0, 1, 0x02, 0x03, 0x04],
            new(size, Channels, Jpeg2000SamplePrecision.ByteBits),
            Jpeg2000EncodingOptions.Default,
            new(Jpeg2000ColorSpace.CyanMagentaYellowBlack, Jpeg2000AlphaAssociation.Straight, default),
            destination,
            token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(destination.WrittenSpan, token);
        var colors = metadata.GetColorSpecifications(token);
        var declaration = colors.MoveNext() && colors.Current.EnumeratedColorSpace == (uint)Jpeg2000ColorSpace.CyanMagentaYellowBlack;
        var opacity = metadata.GetChannelDefinition(Channels - 1);
        var associations = metadata.IsJpx && metadata.Channels == Channels && metadata.ChannelDefinitions == Channels
            && opacity == new Jpeg2000ChannelDefinition(Channels - 1, Jpeg2000ChannelKind.Opacity, 0);
        await Assert.That(declaration).IsTrue();
        await Assert.That(associations).IsTrue();
    }

    /// <summary>Checks that the layer's colour group and opacity override the JP2 defaults.</summary>
    /// <param name="token">Cancels encoding and metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_JpxLayer_OverridesColorAndOpacityDefaults(CancellationToken token)
    {
        const byte HorizontalGrid = 2;
        const byte VerticalGrid = 3;
        const byte VerticalStep = 2;
        var bytes = BuildLayer(token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(bytes, token);
        var colors = metadata.GetColorSpecifications(token);
        var seenFirst = colors.MoveNext() && MatchesLab(colors.Current);
        var seenSecond = colors.MoveNext() && colors.Current.Method == Jpeg2000ColorMethod.Vendor
            && colors.Current.VendorData.SequenceEqual("0123456789abcdef"u8);
        var end = !colors.MoveNext() && colors.Current.Precedence == 0 && colors.Current.Approximation == 0;
        var declaration = metadata.ChannelDefinitions == 0 && metadata.ImplicitOpacity == Jpeg2000AlphaAssociation.Premultiplied
            && metadata.Registration == new Jpeg2000LayerRegistration(HorizontalGrid, VerticalGrid, 1, VerticalStep, 1, 1);
        await Assert.That(seenFirst).IsTrue();
        await Assert.That(seenSecond && end).IsTrue();
        await Assert.That(declaration).IsTrue();
    }

    /// <summary>Applies a JPCH palette override while retaining the default CMAP and using the layer's straight alpha.</summary>
    /// <param name="token">Cancels encoding and metadata reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_JpxCodestream_OverridesPaletteButKeepsMapping(CancellationToken token)
    {
        const long Expected = -2;
        var depth = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false);
        var raw = JpxMetadataInput.Codestream([depth, depth], token);
        var shared = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(shared, "pclr"u8, [0, 1, 1, 0x07, 0xC8]);
        Jp2OpacityInput.WriteBox(shared, "cmap"u8, [0, 0, 1, 0, 0, 1, 0, 0]);
        var component = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(component, "pclr"u8, [0, 1, 1, 0x87, 0xFE]);
        var layer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(layer, "opct"u8, [0]);
        var input = JpxMetadataInput.Wrap(raw, shared.WrittenSpan, component.WrittenSpan, layer.WrittenSpan);
        var metadata = Jpeg2000Decoder.GetFileMetadata(input, token);
        Span<long> columns = stackalloc long[1];
        metadata.CopyPaletteColumn(0, columns, token);
        var sample = columns[0];
        var mapped = metadata.GetChannelMapping(1);
        var opacity = metadata.ImplicitOpacity;
        await Assert.That(sample).IsEqualTo(Expected);
        await Assert.That(mapped).IsEqualTo(new(1, -1));
        await Assert.That(opacity).IsEqualTo(Jpeg2000AlphaAssociation.Straight);
    }

    /// <summary>Copies signed chroma-key samples from a JPX layer and rejects noncanonical sign padding.</summary>
    /// <param name="token">Cancels sample and metadata reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyChromaKey_SignedAndUnsignedPlanes_PreservesNativeKey(CancellationToken token)
    {
        const int Count = 2;
        const long ExpectedSigned = -2;
        const long ExpectedUnsigned = 0xAB;
        var raw = JpxMetadataInput.Codestream([new(SignedDepth, true), new(Jpeg2000SamplePrecision.ByteBits, false)], token);
        var valid = JpxMetadataInput.WrapOpacity(raw, [0x02, 0x02, 0xFF, 0xFE, 0xAB]);
        var malformed = JpxMetadataInput.WrapOpacity(raw, [0x02, 0x02, 0x03, 0xFE, 0xAB]);
        var metadata = Jpeg2000Decoder.GetFileMetadata(valid, token);
        Span<long> samples = stackalloc long[Count + 1];
        samples[^1] = long.MaxValue;
        metadata.CopyChromaKey(samples, token);
        var valuesMatch = metadata.ChromaKeyValues == Count && samples[0] == ExpectedSigned && samples[1] == ExpectedUnsigned
            && samples[^1] == long.MaxValue && metadata.ImplicitOpacity == Jpeg2000AlphaAssociation.None;
        await Assert.That(valuesMatch).IsTrue();
        await Assert.That(() => ReadChannelCount(malformed, token)).Throws<InvalidDataException>();
    }

    /// <summary>Mutates header bytes or truncates the input while exercising checked channel and colour access.</summary>
    /// <param name="token">Cancels the generated cases.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_MutatedHeaders_RemainBounded(CancellationToken token)
    {
        const int Cases = 128;
        var source = BuildLayer(token);
        var mutations = Gen.Select(
            Gen.Int[0, source.Length - 1],
            Gen.Byte[1, byte.MaxValue],
            Gen.Bool,
            static (index, mask, truncate) => new Mutation(index, mask, truncate));
        mutations.Sample(mutation => CanReadMutation(source, mutation, token), iter: Cases, threads: 1);
        await Assert.That(ReadChannelCount(source, token)).IsEqualTo(Jpeg2000Header.ColorComponents + 1);
    }

    /// <summary>Checks that an unwrapped codestream supplies no presentation overrides.</summary>
    /// <param name="metadata">The native metadata.</param>
    /// <param name="token">Cancels colour enumeration.</param>
    /// <returns>Whether only native codestream fields are present.</returns>
    private static bool IsRaw(Jpeg2000FileMetadata metadata, CancellationToken token) => !metadata.IsJpx && metadata.ChannelDefinitions == 0
        && metadata.PaletteColumns == 0 && metadata.PaletteEntries == 0 && metadata.Registration is null
        && !metadata.GetColorSpecifications(token).MoveNext() && metadata.ImplicitOpacity == Jpeg2000AlphaAssociation.None && metadata.ChromaKeyValues == 0;

    /// <summary>Checks the single JP2 sRGB colour declaration.</summary>
    /// <param name="metadata">The wrapped metadata.</param>
    /// <param name="token">Cancels colour enumeration.</param>
    /// <returns>Whether the declaration is exactly the default enumeration.</returns>
    private static bool IsJp2Srgb(Jpeg2000FileMetadata metadata, CancellationToken token)
    {
        var colors = metadata.GetColorSpecifications(token);
        return colors.MoveNext() && colors.Current.EnumeratedColorSpace == (uint)Jpeg2000ColorSpace.Srgb
            && colors.Current.EnumeratedParameters.IsEmpty && colors.Current.CieLabParameters is null
            && !colors.MoveNext() && colors.Current.Method == Jpeg2000ColorMethod.None;
    }

    /// <summary>Builds JPX Lab with a colour group, premultiplied opacity and nonidentity layer registration.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The wrapped input.</returns>
    private static byte[] BuildLayer(CancellationToken token)
    {
        var depth = new Jpeg2000SamplePrecision(Jpeg2000SamplePrecision.ByteBits, false);
        var raw = JpxMetadataInput.Codestream([depth, depth, depth, depth], token);
        var shared = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(shared, "cdef"u8, Jp2PaletteInput.StraightRedGreenBlueAlpha);
        Jp2OpacityInput.WriteBox(shared, "colr"u8, [1, 0, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.Srgb]);
        var colors = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(colors, "colr"u8, [0xFF, 0, 1, 0]);
        Jp2OpacityInput.WriteBox(colors, "colr"u8, [1, 0xFF, 1, 0, 0, 0, 0x0E, .. LabParameters()]);
        Jp2OpacityInput.WriteBox(colors, "colr"u8, [0x04, 1, 1, .. "0123456789abcdef"u8]);
        var layer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(layer, "cgrp"u8, colors.WrittenSpan);
        Jp2OpacityInput.WriteBox(layer, "opct"u8, [1]);
        Jp2OpacityInput.WriteBox(layer, "creg"u8, [0, 0x02, 0, 0x03, 0, 0, 1, 0x02, 1, 1]);
        return JpxMetadataInput.Wrap(raw, shared.WrittenSpan, [], layer.WrittenSpan);
    }

    /// <summary>Checks the enumeration, signed precedence and borrowed Lab parameters.</summary>
    /// <param name="description">The selected COLR declaration.</param>
    /// <returns>Whether all the native fields match.</returns>
    private static bool MatchesLab(Jpeg2000ColorSpecification description)
    {
        const uint D50 = 0x00443530;
        return description is { Method: Jpeg2000ColorMethod.Enumerated, EnumeratedColorSpace: (uint)Jpeg2000ColorSpace.CieLab, Precedence: -1, Approximation: 1 }
            && description.EnumeratedParameters.SequenceEqual(LabParameters()) && description.IccProfile.IsEmpty
            && description.CieLabParameters?.IlluminantCode == D50;
    }

    /// <summary>Specifies seven 32-bit CIELab range, offset and D50 illuminant fields.</summary>
    /// <returns>The EP data for the Lab enumeration.</returns>
    private static ReadOnlySpan<byte> LabParameters() =>
    [
        0, 0, 0, 0x64, 0, 0, 0, 0,
        0, 0, 0, 0xAA, 0, 0, 0, 0x80,
        0, 0, 0, 0xC8, 0, 0, 0, 0x60,
        0, 0x44, 0x35, 0x30,
    ];

    /// <summary>Gets the parsed channel count outside the lifetime of the ref struct.</summary>
    /// <param name="source">The encoded input.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The mapped channel count.</returns>
    private static int ReadChannelCount(byte[] source, CancellationToken token) => Jpeg2000Decoder.GetFileMetadata(source, token).Channels;

    /// <summary>Checks that mutated headers return bounded results or a documented decoding error.</summary>
    /// <param name="source">The original image.</param>
    /// <param name="mutation">The byte mutation or cut point.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>Whether it was parsed or rejected safely.</returns>
    private static bool CanReadMutation(byte[] source, Mutation mutation, CancellationToken token)
    {
        var input = (byte[])source.Clone();
        input[mutation.Index] ^= mutation.Mask;
        try
        {
            var metadata = Jpeg2000Decoder.GetFileMetadata(input.AsSpan(0, mutation.Truncate ? mutation.Index : input.Length), token);
            foreach (var color in metadata.GetColorSpecifications(token))
            {
                _ = color.EnumeratedColorSpace;
            }

            return metadata.Channels > 0 && !metadata.Codestream.IsEmpty;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return true;
        }
    }

    /// <summary>Describes one mutated or truncated JPEG 2000 file.</summary>
    /// <param name="Index">The byte offset.</param>
    /// <param name="Mask">The bits to flip.</param>
    /// <param name="Truncate">Whether to cut the file at the offset.</param>
    private readonly record struct Mutation(int Index, byte Mask, bool Truncate);
}
