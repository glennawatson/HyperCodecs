// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies native sample preservation and single-layer registered presentation.</summary>
public sealed class Jpeg2000RegistrationTests
{
    /// <summary>The three-quarter component displacement in CRG units.</summary>
    private const ushort ThreeQuarters = 0xC000;

    /// <summary>Checks that CRG adjusts both presentation axes without moving the decoded native samples.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WithRegistration_ShiftedComponent_PreservesNativeCoordinates(CancellationToken token)
    {
        const int Width = 5;
        const int Height = 3;
        var size = new ImageSize(Width, Height);
        var offset = new Jpeg2000ComponentRegistration(ThreeQuarters, ThreeQuarters);
        int[] native = [0x11, 0x22, 0x33, 0x44, 0x55, 0x61, 0x62, 0x63, 0x64, 0x65, 0x71, 0x72, 0x73, 0x74, 0x75];
        var source = EncodeGray(size, native, [offset], null, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<Jpeg2000ComponentRegistration> workspace = [default, new(ushort.MaxValue, ushort.MaxValue)];
        var found = metadata.CopyComponentRegistrations(workspace, token) && workspace[0] == offset && workspace[^1].Horizontal == ushort.MaxValue;
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        Span<int> decoded = stackalloc int[Width * Height];
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, decoded, token);
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, decoded, [], token);
        Span<byte> row = stackalloc byte[Width];
        rows.CopyRow(1, [0], row, token);
        var nativeMatches = decoded.SequenceEqual(native) && row.SequenceEqual<byte>([0x61, 0x62, 0x63, 0x64, 0x65]);
        rows.WithRegistration(0, workspace, token).CopyIndexRow(1, 0, row, token);
        await Assert.That(found && nativeMatches && row.SequenceEqual<byte>([0x11, 0x11, 0x22, 0x33, 0x44])).IsTrue();
    }

    /// <summary>Checks registered extents, fractional translations, edge extension and exact ties in native and packed output.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WithRegistration_GeneratedLayerAndComponentPlacement_MatchesSampleCentreSearch(CancellationToken token)
    {
        const int Cases = 128;
        const byte MaximumTerm = 7;
        var axes = Gen.Select(
            Gen.Byte[1, MaximumTerm],
            Gen.Byte[1, MaximumTerm],
            Gen.Byte[0, MaximumTerm],
            Gen.UShort,
            static (grid, step, offset, phase) => new Axis(grid, step, (byte)(offset % grid), phase));
        Gen.Select(axes, axes, static (horizontal, vertical) => new Grid(horizontal, vertical))
            .Sample(grid => MatchesReference(grid, token), iter: Cases, threads: 1);
        await Assert.That(token.IsCancellationRequested).IsFalse();
    }

    /// <summary>Reads a scattered registration and size marker and renders the scaled image.</summary>
    /// <param name="scattered">Whether the referenced registration and codestream cross media boxes.</param>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Load_ReferencedLayerRegistration_UsesRenderedDimensions(bool scattered, CancellationToken token)
    {
        const int Width = 2;
        const int NativeLength = Width * ImageSize.PixelBytes;
        const byte Left = 17;
        const byte Right = 65;
        var raw = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream([Left, Right], new(new(Width, 1), 1, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, raw, token);
        var source = JpxReferenceInput.WrapRegistered(raw.WrittenSpan, new(1, 1, Width, 1, 0, 0), scattered);
        var image = ImageDecoders.Load(source, token);
        var size = new ImageSize(Width + Width, 1);

        await Assert.That(image.Size).IsEqualTo(size);
        await Assert.That(image.Pixels.Span.SequenceEqual([
            Left, Left, Left, byte.MaxValue, Left, Left, Left, byte.MaxValue,
            Right, Right, Right, byte.MaxValue, Right, Right, Right, byte.MaxValue])).IsTrue();
        await Assert.That(() => ImageDecoders.Decode(source, new byte[NativeLength], token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Decodes a JPX file whose component registrations are all the identity.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_IdentityComponentRegistrations_DecodesDirectly(CancellationToken token)
    {
        const byte Value = 0x42;
        var options = Jpeg2000EncodingOptions.Default with { ComponentRegistrations = new Jpeg2000ComponentRegistration[] { default } };
        var raw = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream([Value], new(new(1, 1), 1, Jpeg2000SamplePrecision.ByteBits), options, raw, token);
        var defaults = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(defaults, "colr"u8, [1, 0, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.Grayscale]);

        var image = ImageDecoders.Load(JpxMetadataInput.Wrap(raw.WrittenSpan, defaults.WrittenSpan, [], []), token);

        await Assert.That(image.Pixels.Span.SequenceEqual([Value, Value, Value, byte.MaxValue])).IsTrue();
    }

    /// <summary>Rejects a registration box whose grid is empty.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EmptyGrid_RejectsData() =>
        await Assert.That(static () => Jpeg2000LayerRegistrationBox.Read(new byte[Jpeg2000LayerRegistrationBox.PayloadBytes])).Throws<InvalidDataException>();

    /// <summary>Rejects a referenced registration whose fragments do not total the fixed payload size.</summary>
    /// <param name="length">The referenced payload length.</param>
    /// <param name="message">Text the error message contains.</param>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, "single available codestream")]
    [Arguments(Jpeg2000LayerRegistrationBox.PayloadBytes + 1, "invalid length")]
    public async Task Load_ReferencedRegistrationWrongLength_RejectsData(int length, string message, CancellationToken token)
    {
        var raw = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream([1], new(new(1, 1), 1, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, raw, token);
        var source = JpxReferenceInput.WrapRegistrationPayload(raw.WrittenSpan, new byte[length], true);

        await Assert.That(() => ImageDecoders.Load(source, token)).Throws<InvalidDataException>().WithMessageContaining(message);
    }

    /// <summary>Applies one layer transform to 16-bit colour and its native chroma key.</summary>
    /// <param name="token">Cancels encoding and rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_RegisteredChromaKey_MovesOpacityWithColor(CancellationToken token)
    {
        const int NativeWidth = 2;
        const int RegisteredWidth = 5;
        const byte Scale = 4;
        const byte Gray = 128;
        var registration = new Jpeg2000LayerRegistration(NativeWidth, 1, Scale, 1, 1, 0);
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, default, default) { LayerRegistration = registration, ChromaKey = new[] { 0L } };
        var encoded = new ArrayBufferWriter<byte>();
        var layout = new Jpeg2000PackedLayout(new(NativeWidth, 1), 1, Jpeg2000SamplePrecision.WordBits);
        Jpeg2000Encoder.EncodePackedJpx([0, 0, Gray, 0], layout, Jpeg2000EncodingOptions.Default, file, encoded, token);

        var image = ImageDecoders.Load(encoded.WrittenMemory, token);
        await Assert.That(image.Size).IsEqualTo(new(RegisteredWidth, 1));
        await Assert.That(image.Pixels.Span.SequenceEqual<byte>([
            0, 0, 0, 0, 0, 0, 0, 0,
            Gray, Gray, Gray, byte.MaxValue, Gray, Gray, Gray, byte.MaxValue, Gray, Gray, Gray, byte.MaxValue])).IsTrue();
    }

    /// <summary>Rejects an ambiguous layer size before allocating or decoding a raster.</summary>
    /// <param name="token">Cancels encoding and reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_DuplicateLayerRegistration_RejectsData(CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([new(Jpeg2000SamplePrecision.ByteBits, false)], token);
        var layer = new ArrayBufferWriter<byte>();
        ReadOnlySpan<byte> registration = [0, 1, 0, 1, 0, 0, 1, 1, 0, 0];
        Jp2OpacityInput.WriteBox(layer, "creg"u8, registration);
        Jp2OpacityInput.WriteBox(layer, "creg"u8, registration);
        var encoded = JpxMetadataInput.Wrap(raw, [], [], layer.WrittenSpan);
        await Assert.That(() => ImageDecoders.GetSize(encoded, token)).Throws<InvalidDataException>();
    }

    /// <summary>Compares regular registered rows including full SIMD blocks, a scalar tail and an untouched output guard.</summary>
    /// <param name="doubleWidth">Whether to test paired expansion instead of a shifted consecutive row.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CopyRow_RegularRegistration_WritesEveryNativeCodeInOrder(bool doubleWidth, CancellationToken token)
    {
        const int Width = 67;
        const byte DoubleRate = 2;
        const byte Guard = 0xAA;
        Span<int> samples = stackalloc int[Width];
        for (var x = 0; x < samples.Length; x++)
        {
            samples[x] = x;
        }

        Jpeg2000LayerRegistration? layer = doubleWidth ? new(1, 1, DoubleRate, 1, 0, 0) : null;
        var source = EncodeGray(new(Width, 1), samples, [doubleWidth ? default : new(ThreeQuarters, 0)], layer, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token);
        Span<Jpeg2000ComponentRegistration> offsets = stackalloc Jpeg2000ComponentRegistration[1];
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, samples, [], token).WithRegistration(0, offsets, token);
        Span<byte> result = stackalloc byte[(Width * DoubleRate) + 1];
        var length = doubleWidth ? Width * DoubleRate : Width;
        result[length] = Guard;
        rows.CopyRow(0, [0], result, token);
        var matches = rows.Size.Width == length && result[length] == Guard;
        for (var x = 0; x < length; x++)
        {
            matches &= result[x] == (doubleWidth ? x / DoubleRate : Math.Max(0, x - 1));
        }

        await Assert.That(matches).IsTrue();
    }

    /// <summary>Writes a registered gray channel at the four-byte stride used inside a packed pixel.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteSingle_RegisteredChannelAtPixelStride_WritesEveryNativeCodeInOrder(CancellationToken token)
    {
        const int Width = 8;
        Span<int> samples = stackalloc int[Width];
        for (var x = 0; x < samples.Length; x++)
        {
            samples[x] = x + 1;
        }

        var source = EncodeGray(new(Width, 1), samples, [new(ThreeQuarters, 0)], null, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token);
        Span<Jpeg2000ComponentRegistration> offsets = stackalloc Jpeg2000ComponentRegistration[1];
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, samples, [], token).WithRegistration(0, offsets, token);
        Span<byte> pixels = stackalloc byte[Width * ImageSize.PixelBytes];
        Jpeg2000RowWriter.WriteSingle(rows.GetChannel(0, 0), pixels, ImageSize.PixelBytes, token);
        var matches = true;
        for (var x = 0; x < Width; x++)
        {
            matches &= pixels[x * ImageSize.PixelBytes] == Math.Max(1, x);
        }

        await Assert.That(matches).IsTrue();
    }

    /// <summary>Rejects pair alignment for an unregistered component sampled every third column.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsAlignedPair_ThirdColumnSampling_IsFalse(CancellationToken token)
    {
        const int Width = 2;
        const int Sampling = 3;
        var size = new ImageSize(Width, 1);
        Span<Jpeg2000ComponentPlane> encoded = [new(new(1, 1), 0, 0, 0, Sampling, 1, new(Jpeg2000SamplePrecision.ByteBits, false))];
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream([0x40], size, encoded, Jpeg2000EncodingOptions.Default, output, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(output.WrittenSpan.ToArray(), token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        Span<int> samples = stackalloc int[1];
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token);
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, samples, [], token);
        await Assert.That(rows.GetChannel(0, 0).IsAlignedPair(Width)).IsFalse();
    }

    /// <summary>Checks that missing and zero registration retain the same samples and output dimensions.</summary>
    /// <param name="includeMarker">Whether to encode explicit zero displacement.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WithRegistration_ZeroPlacement_WritesNativeRow(bool includeMarker, CancellationToken token)
    {
        const int Width = 3;
        var size = new ImageSize(Width, 1);
        var source = EncodeGray(size, [0x23, 0x45, 0x67], includeMarker ? [default] : [], null, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<Jpeg2000ComponentRegistration> workspace = [new(ThreeQuarters, ThreeQuarters), new(1, 1)];
        var copied = metadata.CopyComponentRegistrations(workspace, token) == includeMarker && workspace[0] == default && workspace[1] == new Jpeg2000ComponentRegistration(1, 1);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        Span<int> samples = stackalloc int[Width];
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token);
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, samples, [], token).WithRegistration(0, workspace, token);
        Span<byte> row = stackalloc byte[Width];
        rows.CopyRow(0, [0], row, token);
        await Assert.That(copied && rows.Size == size && row.SequenceEqual<byte>([0x23, 0x45, 0x67])).IsTrue();
    }

    /// <summary>Checks that a reduced plane retains the CRG offset in original, not reduced, sample units.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WithRegistration_ReducedPlane_UsesOriginalSampleSpacing(CancellationToken token)
    {
        const int Width = 4;
        const int ReducedWidth = Width / 2;
        const int Height = 2;
        var size = new ImageSize(Width, Height);
        var source = EncodeGray(size, [0, 0x20, 0x40, 0x60, 0, 0x20, 0x40, 0x60], [new(ThreeQuarters, 0)], null, 1, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, 1, token);
        Span<int> samples = stackalloc int[ReducedWidth];
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, 1, token);
        Span<Jpeg2000ComponentRegistration> offsets = stackalloc Jpeg2000ComponentRegistration[1];
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, samples, [], token).WithRegistration(1, offsets, token);
        Span<byte> row = stackalloc byte[ReducedWidth];
        rows.CopyRow(0, [0], row, token);
        var matches = samples[0] != samples[1] && row[0] == samples[0] && row[1] == samples[1];
        await Assert.That(matches).IsTrue();
        await Assert.That(() => RegisterAtWrongReduction(source, token)).Throws<ArgumentException>();
    }

    /// <summary>Rejects a registered layer whose expanded width exceeds the image size type.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PresentationGrid_ExcessiveLayerExtent_ThrowsInvalidData()
    {
        const byte DoubleRate = 2;
        var bounds = new Jpeg2000Bounds(0, 0, int.MaxValue, 1);
        var registration = new Jpeg2000LayerRegistration(1, 1, DoubleRate, 1, 0, 0);
        await Assert.That(() => Jpeg2000PresentationGrid.Create(default, bounds, registration, 0)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects duplicate or incorrectly sized markers during metadata extraction and native decoding.</summary>
    /// <param name="duplicate">Whether to duplicate the marker rather than corrupt its length.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Registration_InvalidMarker_ThrowsInvalidData(bool duplicate, CancellationToken token)
    {
        var source = EncodeGray(new(1, 1), [0], [new(1, 1)], null, token);
        var marker = source.AsSpan().IndexOf<byte>([0xFF, 0x63]);
        var length = BinaryPrimitives.ReadUInt16BigEndian(source.AsSpan(marker + sizeof(ushort)));
        if (duplicate)
        {
            var markerLength = length + sizeof(ushort);
            var expanded = new byte[source.Length + markerLength];
            source.AsSpan(0, marker + markerLength).CopyTo(expanded);
            source.AsSpan(marker).CopyTo(expanded.AsSpan(marker + markerLength));
            source = expanded;
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(marker + sizeof(ushort)), sizeof(ushort));
        }

        await Assert.That(() => ReadRegistration(source, token)).Throws<InvalidDataException>();
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(source, new int[1], token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a combined file whose registration entries do not match the native component count.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackedJpx_WrongComponentRegistrationCount_WritesNothing(CancellationToken token)
    {
        var output = new ArrayBufferWriter<byte>();
        var registration = new Jpeg2000ComponentRegistration[] { default, default };
        var options = Jpeg2000EncodingOptions.Default with { ComponentRegistrations = registration };
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.None, default);
        await Assert.That(() => Jpeg2000Encoder.EncodePackedJpx([0], new(new(1, 1), 1, Jpeg2000SamplePrecision.ByteBits), options, file, output, token))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsZero();
    }

    /// <summary>Rejects JP2 layer placement and invalid JPX placement before writing a wrapper.</summary>
    /// <param name="jpx">Whether the caller requests JPX instead of JP2.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodePacked_InvalidLayerPlacement_WritesNothing(bool jpx, CancellationToken token)
    {
        var output = new ArrayBufferWriter<byte>();
        var layout = new Jpeg2000PackedLayout(new(1, 1), 1, Jpeg2000SamplePrecision.ByteBits);
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.None, default) { LayerRegistration = new(1, 1, 1, 1, (byte)(jpx ? 1 : 0), 0) };
        if (jpx)
        {
            await Assert.That(() => Jpeg2000Encoder.EncodePackedJpx([0], layout, Jpeg2000EncodingOptions.Default, file, output, token)).Throws<ArgumentOutOfRangeException>();
        }
        else
        {
            await Assert.That(() => Jpeg2000Encoder.EncodePackedJp2([0], layout, Jpeg2000EncodingOptions.Default, file, output, token)).Throws<ArgumentOutOfRangeException>();
        }

        await Assert.That(output.WrittenCount).IsZero();
    }

    /// <summary>Applies a nonzero luma offset when the image registry itself converts an sYCC JP2.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SyccJp2_AppliesComponentRegistration(CancellationToken token)
    {
        const int Width = 3;
        const byte Neutral = 128;
        var size = new ImageSize(Width, 1);
        byte[] packed = [0x11, Neutral, Neutral, 0x22, Neutral, Neutral, 0x33, Neutral, Neutral];
        var file = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { ComponentRegistrations = new Jpeg2000ComponentRegistration[] { new(ThreeQuarters, 0), default, default } };
        var declaration = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Sycc, Jpeg2000AlphaAssociation.None, default);
        Jpeg2000Encoder.EncodePackedJp2(packed, new(size, Jpeg2000Header.ColorComponents, Jpeg2000SamplePrecision.ByteBits), options, declaration, file, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var actual = ImageDecoders.Decode(file.WrittenMemory, output, token);
        ReadOnlySpan<byte> expected = [0x11, 0x11, 0x11, byte.MaxValue, 0x11, 0x11, 0x11, byte.MaxValue, 0x22, 0x22, 0x22, byte.MaxValue];
        await Assert.That(actual == size && output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Places one registered colour channel of an sRGB JP2 independently of the others.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RegisteredRedGreenBlueJp2_KeepsUnregisteredChannels(CancellationToken token)
    {
        const int Width = 3;
        const byte Green = 0x44;
        const byte Blue = 0x55;
        var size = new ImageSize(Width, 1);
        byte[] packed = [0x11, Green, Blue, 0x22, Green, Blue, 0x33, Green, Blue];
        var file = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { ComponentRegistrations = new Jpeg2000ComponentRegistration[] { new(ThreeQuarters, 0), default, default } };
        var declaration = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Srgb, Jpeg2000AlphaAssociation.None, default);
        Jpeg2000Encoder.EncodePackedJp2(packed, new(size, Jpeg2000Header.ColorComponents, Jpeg2000SamplePrecision.ByteBits), options, declaration, file, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];

        var actual = ImageDecoders.Decode(file.WrittenMemory, output, token);

        await Assert.That(actual).IsEqualTo(size);
        await Assert.That(output[1]).IsEqualTo(Green);
        await Assert.That(output[ImageSize.PixelBytes + 1]).IsEqualTo(Green);
    }

    /// <summary>Writes the exact native image with optional CRG and CREG markers.</summary>
    /// <param name="size">The reference image dimensions.</param>
    /// <param name="samples">The original grayscale samples.</param>
    /// <param name="component">One CRG entry or an empty array.</param>
    /// <param name="layer">The optional JPX layer placement, or null for a raw codestream.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The generated file bytes.</returns>
    private static byte[] EncodeGray(ImageSize size, ReadOnlySpan<int> samples, Jpeg2000ComponentRegistration[] component, Jpeg2000LayerRegistration? layer, CancellationToken token) =>
        EncodeGray(size, samples, component, layer, 0, token);

    /// <summary>Writes native samples with a selected number of wavelet decompositions.</summary>
    /// <param name="size">The reference image dimensions.</param>
    /// <param name="samples">The original grayscale samples.</param>
    /// <param name="component">One CRG entry or an empty array.</param>
    /// <param name="layer">The optional JPX layer placement, or null for a raw codestream.</param>
    /// <param name="levels">The number of wavelet decompositions.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The generated file bytes.</returns>
    private static byte[] EncodeGray(ImageSize size, ReadOnlySpan<int> samples, Jpeg2000ComponentRegistration[] component, Jpeg2000LayerRegistration? layer, int levels, CancellationToken token)
    {
        Span<Jpeg2000ComponentPlane> planes = [new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false))];
        var options = Jpeg2000EncodingOptions.Default with { ComponentRegistrations = component, DecompositionLevels = levels };
        var output = new ArrayBufferWriter<byte>();
        if (layer.HasValue)
        {
            var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.None, default) { LayerRegistration = layer };
            Jpeg2000Encoder.EncodePlanarJpx(samples, size, planes, options, file, output, token);
        }
        else
        {
            Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, output, token);
        }

        return output.WrittenSpan.ToArray();
    }

    /// <summary>Compares each rendered sample with an independent search in the continuous registered grid.</summary>
    /// <param name="grid">The generated axis placements.</param>
    /// <param name="token">Cancels evaluation.</param>
    /// <returns>Whether all output samples match.</returns>
    private static bool MatchesReference(Grid grid, CancellationToken token)
    {
        const int Width = 4;
        const int Height = 3;
        var (horizontal, vertical) = grid;
        var registration = new Jpeg2000LayerRegistration(horizontal.Denominator, vertical.Denominator, horizontal.Scale, vertical.Scale, horizontal.Translation, vertical.Translation);
        var source = EncodeGray(new(Width, Height), [0, 1, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B], [new(horizontal.Component, vertical.Component)], registration, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        Span<int> samples = stackalloc int[Width * Height];
        _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token);
        Span<Jpeg2000ComponentRegistration> offsets = stackalloc Jpeg2000ComponentRegistration[1];
        var rows = Jpeg2000SampleRows.Create(metadata, layout, planes, samples, [], token).WithRegistration(0, offsets, token);
        var expected = new ImageSize(horizontal.Extent(Width), vertical.Extent(Height));
        return metadata.Registration == registration && rows.Size == expected && RowsMatch(rows, grid, Width, Height, token)
            && PackedMatches(source, expected, new(Width, Height), grid, token);
    }

    /// <summary>Checks the public dimensions, nearest-sample RGBA bytes, and unused tail.</summary>
    /// <param name="source">The generated JPX file.</param>
    /// <param name="expected">The outward-rounded layer dimensions.</param>
    /// <param name="native">The unregistered source dimensions.</param>
    /// <param name="grid">The independent axis model.</param>
    /// <param name="token">Cancels rendering.</param>
    /// <returns>Whether the registered packed image matches the reference.</returns>
    private static bool PackedMatches(byte[] source, ImageSize expected, ImageSize native, Grid grid, CancellationToken token)
    {
        const byte Guard = 0xA5;
        var pixels = new byte[expected.RedGreenBlueAlphaByteCount + 1];
        pixels[^1] = Guard;
        return ImageDecoders.GetSize(source, token) == expected && ImageDecoders.Decode(source, pixels, token) == expected
            && pixels[^1] == Guard && PackedPixelsMatch(pixels, expected, native, grid);
    }

    /// <summary>Compares each packed pixel against a brute-force search of the original sample centres.</summary>
    /// <param name="pixels">The packed RGBA layer.</param>
    /// <param name="size">The rendered layer dimensions.</param>
    /// <param name="native">The unregistered image dimensions.</param>
    /// <param name="grid">The independent axis model.</param>
    /// <returns>Whether all rendered samples match.</returns>
    private static bool PackedPixelsMatch(ReadOnlySpan<byte> pixels, ImageSize size, ImageSize native, Grid grid)
    {
        for (var y = 0; y < size.Height; y++)
        {
            var rowOffset = grid.Vertical.FindNearest(y, native.Height) * native.Width;
            for (var x = 0; x < size.Width; x++)
            {
                var expected = (byte)(rowOffset + grid.Horizontal.FindNearest(x, native.Width));
                var offset = ((y * size.Width) + x) * ImageSize.PixelBytes;
                if (!pixels.Slice(offset, ImageSize.PixelBytes).SequenceEqual([expected, expected, expected, byte.MaxValue]))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Checks every destination column on each generated row.</summary>
    /// <param name="rows">The reader on the registered layer grid.</param>
    /// <param name="grid">The independent axis model.</param>
    /// <param name="width">The native width.</param>
    /// <param name="height">The native height.</param>
    /// <param name="token">Cancels copying.</param>
    /// <returns>Whether every destination byte selects the expected coordinate.</returns>
    private static bool RowsMatch(Jpeg2000SampleRows rows, Grid grid, int width, int height, CancellationToken token)
    {
        const int MaximumWidth = 32;
        Span<byte> row = stackalloc byte[MaximumWidth];
        for (var y = 0; y < rows.Size.Height; y++)
        {
            rows.CopyRow(y, [0], row, token);
            var rowOffset = grid.Vertical.FindNearest(y, height) * width;
            for (var x = 0; x < rows.Size.Width; x++)
            {
                if (row[x] != rowOffset + grid.Horizontal.FindNearest(x, width))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Reads the CRG from a test codestream outside the assertion's lambda.</summary>
    /// <param name="source">The complete or malformed codestream.</param>
    /// <param name="token">Cancels metadata enumeration.</param>
    private static void ReadRegistration(byte[] source, CancellationToken token)
    {
        Span<Jpeg2000ComponentRegistration> result = stackalloc Jpeg2000ComponentRegistration[1];
        _ = Jpeg2000Decoder.GetFileMetadata(source, token).CopyComponentRegistrations(result, token);
    }

    /// <summary>Requests a full-resolution registration from a reader that holds reduced samples.</summary>
    /// <param name="source">The codestream with at least two resolution levels.</param>
    /// <param name="token">Cancels parsing.</param>
    private static void RegisterAtWrongReduction(byte[] source, CancellationToken token)
    {
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, 1, token);
        var samples = new int[layout.SampleCount];
        Span<Jpeg2000ComponentRegistration> offsets = stackalloc Jpeg2000ComponentRegistration[1];
        _ = Jpeg2000SampleRows.Create(metadata, layout, planes, samples, [], token).WithRegistration(0, offsets, token);
    }

    /// <summary>Models one axis in fractions of the original sample spacing.</summary>
    /// <param name="Denominator">The layer scale denominator.</param>
    /// <param name="Scale">The layer scale numerator.</param>
    /// <param name="Translation">The layer translation numerator.</param>
    /// <param name="Component">The fractional component displacement.</param>
    private readonly record struct Axis(byte Denominator, byte Scale, byte Translation, ushort Component)
    {
        /// <summary>The number of component displacement units in one sample spacing.</summary>
        private const decimal RegistrationUnit = 65536M;

        /// <summary>Gets the registered image edge rounded up to complete output samples.</summary>
        /// <param name="count">The unregistered extent.</param>
        /// <returns>The number of output positions.</returns>
        internal int Extent(int count) => (int)decimal.Ceiling((((decimal)count * Scale) + Translation) / Denominator);

        /// <summary>Searches all native centres and keeps the first minimum.</summary>
        /// <param name="position">The output position.</param>
        /// <param name="count">The number of native samples.</param>
        /// <returns>The nearest sample index.</returns>
        internal int FindNearest(int position, int count)
        {
            var nearest = 0;
            var bestDistance = decimal.MaxValue;
            for (var sample = 0; sample < count; sample++)
            {
                var centre = ((sample + (Component / RegistrationUnit)) * Scale) + Translation;
                var distance = Math.Abs(((decimal)position * Denominator) - centre);
                if (distance >= bestDistance)
                {
                    continue;
                }

                nearest = sample;
                bestDistance = distance;
            }

            return nearest;
        }
    }

    /// <summary>Holds the independent horizontal and vertical placements.</summary>
    /// <param name="Horizontal">The placement along the columns.</param>
    /// <param name="Vertical">The placement along the rows.</param>
    private readonly record struct Grid(Axis Horizontal, Axis Vertical);
}
