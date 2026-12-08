// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies that local JPX cross-references have the same effect as embedded boxes.</summary>
public sealed class Jpeg2000CrossReferenceTests
{
    /// <summary>Recognises exactly the box types that change the presentation.</summary>
    /// <param name="type">The referenced box type.</param>
    /// <param name="presentation">Whether the box affects the presentation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x63677270U, true)]
    [Arguments(0x636F6C72U, true)]
    [Arguments(0x63646566U, true)]
    [Arguments(0x6F706374U, true)]
    [Arguments(0x63726567U, true)]
    [Arguments(0x70636C72U, true)]
    [Arguments(0x636D6170U, true)]
    [Arguments(0x6C626C20U, false)]
    [Arguments(0U, false)]
    [Arguments(0xFFFFFFFFU, false)]
    [Arguments(0x63677271U, false)]
    [Arguments(0x6367726FU, false)]
    [Arguments(0x636F6C73U, false)]
    [Arguments(0x636F6C71U, false)]
    [Arguments(0x63646567U, false)]
    [Arguments(0x63646565U, false)]
    [Arguments(0x6F706375U, false)]
    [Arguments(0x6F706373U, false)]
    [Arguments(0x63726568U, false)]
    [Arguments(0x63726566U, false)]
    [Arguments(0x70636C73U, false)]
    [Arguments(0x70636C71U, false)]
    [Arguments(0x636D6171U, false)]
    [Arguments(0x636D616FU, false)]
    public async Task IsPresentation_BoxType_MatchesThePresentationBoxes(uint type, bool presentation) =>
        await Assert.That(Jpeg2000CrossReferences.IsPresentation(type)).IsEqualTo(presentation);

    /// <summary>Applies referenced palette, colour, alpha and placement in the normal image reader.</summary>
    /// <param name="scattered">Whether the referenced payloads cross media boxes.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Load_ReferencedBoxes_ResolvesColorAndOpacity(bool scattered, CancellationToken token)
    {
        const byte Opacity = 128;
        const byte Color = JpxReferenceInput.PaletteSample;
        var source = CreateMapped(scattered, token);
        var image = ImageDecoders.Load(source, token);
        await Assert.That(image.Pixels.Span.SequenceEqual([Color, Color, Color, Opacity])).IsTrue();
    }

    /// <summary>Borrows adjacent payloads and keeps scattered payloads in separate portions of the caller's scratch.</summary>
    /// <param name="scattered">Whether the referenced payloads cross media boxes.</param>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GetFileMetadata_ReferencedBoxes_ReportsMappedChannels(bool scattered, CancellationToken token)
    {
        const int ChannelCount = 2;
        const int ScratchBytes = 52;
        var source = CreateMapped(scattered, token);
        var length = Jpeg2000Decoder.GetPresentationScratchByteCount(source, token);
        var scratch = new byte[length + 1];
        scratch[^1] = byte.MaxValue;
        var metadata = scattered
            ? Jpeg2000Decoder.GetFileMetadata(source, [], scratch, token)
            : Jpeg2000Decoder.GetFileMetadata(source, token);
        var matches = metadata.Channels == ChannelCount && metadata.PaletteEntries == 1 && metadata.PaletteColumns == 1
            && metadata.ChannelDefinitions == ChannelCount && metadata.Registration is { IsIdentity: true };
        var colors = metadata.GetColorSpecifications(token);
        var gray = colors.MoveNext() && colors.Current.EnumeratedColorSpace == (uint)Jpeg2000ColorSpace.Grayscale;

        await Assert.That(length).IsEqualTo(scattered ? ScratchBytes : 0);
        await Assert.That(matches && gray).IsTrue();
        await Assert.That(scratch[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects insufficient or overlapping presentation storage rather than overwriting the input.</summary>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFileMetadata_InvalidPresentationBuffer_RejectsWithoutMutation(CancellationToken token)
    {
        var source = CreateMapped(true, token);
        var original = source.AsSpan().ToArray();
        await Assert.That(() => Jpeg2000Decoder.GetFileMetadata(source, token).Channels).Throws<NotSupportedException>();
        await Assert.That(() => Jpeg2000Decoder.GetFileMetadata(source, [], [], token).Channels).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Decoder.GetFileMetadata(source, [], source, token).Channels).Throws<ArgumentException>();
        await Assert.That(source.AsSpan().SequenceEqual(original)).IsTrue();
    }

    /// <summary>Checks that fragment bounds are validated before the backing bytes are used.</summary>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPresentationScratchByteCount_OutOfFileReference_RejectsData(CancellationToken token)
    {
        var source = CreateMapped(true, token);
        var offset = source.AsSpan().IndexOf("flst"u8) + sizeof(uint) + sizeof(ushort);
        BinaryPrimitives.WriteUInt64BigEndian(source.AsSpan(offset), (ulong)source.Length);
        await Assert.That(() => Jpeg2000Decoder.GetPresentationScratchByteCount(source, token)).Throws<InvalidDataException>();
    }

    /// <summary>Assembles fragmented codestream and presentation payloads in disjoint regions.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_ReferencedOpacityAndFragmentedCodestream_UsesBothWorkspaces(CancellationToken token)
    {
        const byte Opacity = 128;
        const byte Color = JpxReferenceInput.PaletteSample;
        var raw = CreateCodestream(token);
        var source = JpxReferenceInput.Wrap(raw, scattered: true, mappedOpacity: true, fragmentedCodestream: true, implicitOpacity: true);
        var codestreamBytes = Jpeg2000Decoder.GetCodestreamScratchByteCount(source, token);
        var presentationBytes = Jpeg2000Decoder.GetPresentationScratchByteCount(source, token);
        var scratch = new byte[codestreamBytes + presentationBytes];
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, scratch.AsSpan(0, codestreamBytes), scratch.AsSpan(codestreamBytes), token);
        var matches = metadata.Codestream.SequenceEqual(raw) && metadata.ImplicitOpacity == Jpeg2000AlphaAssociation.Straight;
        var image = ImageDecoders.Load(source, token);

        await Assert.That(matches).IsTrue();
        await Assert.That(image.Pixels.Span.SequenceEqual([Color, Color, Color, Opacity])).IsTrue();
        await Assert.That(() => Jpeg2000Decoder.GetFileMetadata(source, scratch, scratch, token).Channels).Throws<ArgumentException>();
    }

    /// <summary>Builds a two-component reference input with a zero palette index and half opacity.</summary>
    /// <param name="scattered">Whether the references need assembly.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The JPX file.</returns>
    private static byte[] CreateMapped(bool scattered, CancellationToken token) => JpxReferenceInput.Wrap(CreateCodestream(token), scattered, mappedOpacity: true);

    /// <summary>Encodes the mapped index and opacity sample as native planes.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The encoded sample planes.</returns>
    private static byte[] CreateCodestream(CancellationToken token)
    {
        const int Bits = Jpeg2000SamplePrecision.ByteBits;
        return JpxMetadataInput.Codestream([new(Bits, true), new(Bits, false)], token);
    }
}
