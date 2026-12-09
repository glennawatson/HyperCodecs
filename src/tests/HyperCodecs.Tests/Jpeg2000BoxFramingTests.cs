// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks JP2 and JPX box framing at both native metadata and pixel decoding entry points.</summary>
public sealed class Jpeg2000BoxFramingTests
{
    /// <summary>Gets a byte-depth source component description.</summary>
    private static readonly Jpeg2000SamplePrecision Depth = new(Jpeg2000SamplePrecision.ByteBits, false);

    /// <summary>Reads a complete extended-length box and rejects a truncated extended header.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_ExtendedLength_RequiresCompleteHeader(CancellationToken token)
    {
        const int Extended = Jp2Boxes.HeaderSize + sizeof(ulong);
        var raw = JpxMetadataInput.Codestream([Depth], token);
        var ordinary = JpxMetadataInput.Wrap(raw, [], [], []);
        var prefix = ordinary.Length - raw.Length - Jp2Boxes.HeaderSize;
        var truncated = new byte[prefix + Jp2Boxes.HeaderSize];
        var output = new byte[prefix + Extended + raw.Length];
        ordinary.AsSpan(0, prefix + Jp2Boxes.HeaderSize).CopyTo(output);
        var box = output.AsSpan(prefix);
        BinaryPrimitives.WriteUInt32BigEndian(box, 1);
        BinaryPrimitives.WriteUInt64BigEndian(box[Jp2Boxes.HeaderSize..], (ulong)(Extended + raw.Length));
        raw.CopyTo(box[Extended..]);
        output.AsSpan(0, truncated.Length).CopyTo(truncated);
        var matches = Jpeg2000Decoder.GetFileMetadata(output, token).Codestream.SequenceEqual(raw);
        await Assert.That(matches).IsTrue();
        await Assert.That(() => GetChannels(truncated, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a short file type box and a reader requirements box that cannot contain its advertised masks.</summary>
    /// <param name="token">Cancels header discovery.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPlanarInformation_TruncatedBrandOrRequirements_RejectsData(CancellationToken token)
    {
        var output = new ArrayBufferWriter<byte>();
        output.Write(Jpeg2000Image.Jp2Signature);
        Jp2OpacityInput.WriteBox(output, "ftyp"u8, "jpx "u8);
        var shortBrand = output.WrittenSpan.ToArray();
        output.ResetWrittenCount();
        output.Write(Jpeg2000Image.Jp2Signature);
        Jp2OpacityInput.WriteBox(output, "ftyp"u8, [.. "jpx "u8, 0, 0, 0, 0, .. "jpx "u8]);
        Jp2OpacityInput.WriteBox(output, "rreq"u8, [0x08, 0, 0, 0, 0, 0, 0]);
        var shortRequirements = output.WrittenSpan.ToArray();
        await Assert.That(() => GetComponentCount(shortBrand, token)).Throws<InvalidDataException>();
        await Assert.That(() => GetComponentCount(shortRequirements, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects absent codestream data and additional codestreams or compositing layers.</summary>
    /// <param name="token">Cancels encoding and metadata discovery.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_EmptyAndMultipleSources_RejectsUnsupportedLayout(CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([Depth], token);
        var empty = JpxMetadataInput.Wrap([], [], [], []);
        var output = new ArrayBufferWriter<byte>();
        output.Write(JpxMetadataInput.Wrap(raw, [], [], []));
        Jp2OpacityInput.WriteBox(output, "jp2c"u8, raw);
        var multiple = output.WrittenSpan.ToArray();
        output.ResetWrittenCount();
        output.Write(JpxMetadataInput.Wrap(raw, [], [], []));
        Jp2OpacityInput.WriteBox(output, "jplh"u8, []);
        Jp2OpacityInput.WriteBox(output, "jplh"u8, []);
        var layers = output.WrittenSpan.ToArray();
        await Assert.That(() => GetChannels(empty, token)).Throws<InvalidDataException>();
        await Assert.That(() => GetChannels(multiple, token)).Throws<NotSupportedException>();
        await Assert.That(() => GetChannels(layers, token)).Throws<NotSupportedException>();
    }

    /// <summary>Leaves unsupported JP2 direct-RGBA component layouts to the native APIs.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RedGreenBlueAlphaRestrictions_DoNotLimitNativeMetadata(CancellationToken token)
    {
        const int Components = 5;
        const byte CyanMagentaYellowBlack = (byte)Jpeg2000ColorSpace.CyanMagentaYellowBlack;
        var raw = JpxMetadataInput.Codestream([Depth, Depth, Depth, Depth, Depth], token);
        var extraComponents = Jp2PaletteInput.Wrap(raw, false, [], [], [0, 1, 0, 0, 0, 0, 0, 1]);
        var unknownColor = Jp2PaletteInput.WrapColor(raw, [1, 0, 0, 0, 0, 0, CyanMagentaYellowBlack], [], [], []);
        var reservedColorMethod = Jp2PaletteInput.WrapColor(raw, [0xFF, 0, 0, 0], [], [], []);
        var missingImageHeader = Jp2PaletteInput.Wrap(raw, false, [], [], []);
        missingImageHeader[missingImageHeader.AsSpan().IndexOf("ihdr"u8)] ^= 1;
        await Assert.That(GetChannels(extraComponents, token)).IsEqualTo(Components);
        await Assert.That(() => ImageDecoders.Load(extraComponents, token)).Throws<NotSupportedException>();
        await Assert.That(() => ImageDecoders.Load(unknownColor, token)).Throws<NotSupportedException>();
        await Assert.That(() => ImageDecoders.Load(reservedColorMethod, token)).Throws<InvalidDataException>();
        await Assert.That(() => ImageDecoders.Load(missingImageHeader, token)).Throws<InvalidDataException>();
    }

    /// <summary>Preserves parameters of registered colour spaces the library does not interpret.</summary>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_UnknownEnumeration_BorrowsItsParameterBytes(CancellationToken token)
    {
        const uint Space = 0xDEADBEEFU;
        var raw = JpxMetadataInput.Codestream([Depth], token);
        var header = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(header, "colr"u8, [1, 0, 1, 0xDE, 0xAD, 0xBE, 0xEF, 0x80]);
        var file = JpxMetadataInput.Wrap(raw, header.WrittenSpan, [], []);
        var colors = Jpeg2000Decoder.GetFileMetadata(file, token).GetColorSpecifications(token);
        ReadOnlySpan<byte> parameter = [0x80];
        var matches = colors.MoveNext() && colors.Current.EnumeratedColorSpace == Space
            && colors.Current.EnumeratedParameters.SequenceEqual(parameter);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Rejects a registration containing no reference to the image codestream.</summary>
    /// <param name="token">Cancels metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_TruncatedRegistration_RejectsUnboundGrid(CancellationToken token)
    {
        var raw = JpxMetadataInput.Codestream([Depth], token);
        var layer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(layer, "creg"u8, [0, 1, 0, 1]);
        var file = JpxMetadataInput.Wrap(raw, [], [], layer.WrittenSpan);
        await Assert.That(() => GetChannels(file, token)).Throws<InvalidDataException>();
    }

    /// <summary>Runs native codestream discovery without allocating descriptors.</summary>
    /// <param name="file">The wrapped image.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The native component count.</returns>
    private static int GetComponentCount(byte[] file, CancellationToken token)
    {
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        return Jpeg2000Decoder.GetPlanarInformation(file, planes, token).Components;
    }

    /// <summary>Runs the metadata reader and obtains its channel count.</summary>
    /// <param name="file">The wrapped image.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The logical channel count.</returns>
    private static int GetChannels(byte[] file, CancellationToken token) => Jpeg2000Decoder.GetFileMetadata(file, token).Channels;
}
