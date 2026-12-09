// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using static HyperCodecs.Tests.DjvuTestFiles;

namespace HyperCodecs.Tests;

/// <summary>Checks DjVu document framing, directories and chunk alignment through the public entry point.</summary>
public sealed class DjvuContainerTests
{
    /// <summary>The bytes before the first chunk of a document form: signature, form header and form type.</summary>
    private const int DocumentChunkStart = 4 + 8 + 4;

    /// <summary>The length of a chunk header.</summary>
    private const int ChunkHeaderLength = 8;

    /// <summary>The directory flag byte for a version 1 bundled directory.</summary>
    private const byte BundledVersionOne = 0x81;

    /// <summary>The index of the first component offset in a directory payload.</summary>
    private const int FirstOffsetIndex = 3;

    /// <summary>The index of the second component offset in a directory payload.</summary>
    private const int SecondOffsetIndex = FirstOffsetIndex + sizeof(uint);

    /// <summary>An offset that lies beyond any test document.</summary>
    private const uint FarOffset = 0x00FF_0000;

    /// <summary>Counts the single page of a plain page document.</summary>
    /// <param name="cancellationToken">Cancels the count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPageCount_SinglePage_ReturnsOne(CancellationToken cancellationToken)
    {
        var source = Wrap(CreateStripedPage(0x02));

        await Assert.That(DjvuImages.GetPageCount(source, cancellationToken)).IsEqualTo(1);
        await Assert.That(() => DjvuImages.GetSize(source, 1, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => DjvuImages.GetSize(source, -1, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Counts no pages in a bundled directory that lists none.</summary>
    /// <param name="cancellationToken">Cancels the count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPageCount_EmptyDirectory_ReturnsZero(CancellationToken cancellationToken)
    {
        var source = CreateDocument([BundledVersionOne, 0, 0]);

        await Assert.That(DjvuImages.GetPageCount(source, cancellationToken)).IsEqualTo(0);
        await Assert.That(() => DjvuImages.GetSize(source, 0, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects a document whose outer structure is damaged.</summary>
    /// <param name="cancellationToken">Cancels the count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPageCount_DamagedOuterStructure_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var page = CreateStripedPage(0x02);
        var badPadding = CreateChunk("FORM"u8, [.. "DJVU"u8, 1]);
        badPadding[^1] = 1;

        await Assert.That(() => DjvuImages.GetPageCount(page, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => DjvuImages.GetPageCount(Wrap(CreateChunk("DATA"u8, "DJVU"u8)), cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => DjvuImages.GetPageCount([.. Wrap(page), 0, 0], cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => DjvuImages.GetPageCount(Wrap(CreateChunk("FORM"u8, [1])), cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => DjvuImages.GetPageCount(Wrap(badPadding), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an outer form that is neither a page nor a document.</summary>
    /// <param name="cancellationToken">Cancels the count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPageCount_UnknownFormType_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var source = Wrap(CreateForm("DJVI"u8));

        await Assert.That(() => DjvuImages.GetPageCount(source, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Accepts a form whose last chunk is odd-sized and has no trailing alignment byte.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_OddFinalChunkWithoutPadding_ReadsPage(CancellationToken cancellationToken)
    {
        byte[] payload = [.. "DJVU"u8, .. CreateInformation(MaskWidth, MaskRows), .. "ANTa"u8, 0, 0, 0, 1, 7];

        // CreateChunk pads the odd form; drop the pad so the last chunk ends the file unpadded.
        var source = Wrap(CreateChunk("FORM"u8, payload)[..^1]);

        await Assert.That(DjvuImages.GetSize(source, 0, cancellationToken)).IsEqualTo(new(MaskWidth, MaskRows));
    }

    /// <summary>Rejects directories that are absent, short or unsupported.</summary>
    /// <param name="directory">The directory chunk payload.</param>
    /// <param name="cancellationToken">Cancels the count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new byte[] { BundledVersionOne, 0 })]
    [Arguments(new byte[] { BundledVersionOne, 0, 2, 0, 0, 0, 0 })]
    public async Task GetPageCount_DamagedDirectory_ThrowsInvalidData(byte[] directory, CancellationToken cancellationToken)
    {
        var source = CreateDocument(directory);

        await Assert.That(() => DjvuImages.GetPageCount(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a document whose first chunk is not the directory.</summary>
    /// <param name="cancellationToken">Cancels the count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPageCount_FirstChunkNotDirectory_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Wrap(CreateForm("DJVM"u8, CreateChunk("NAVM"u8, [BundledVersionOne, 0, 0])));

        await Assert.That(() => DjvuImages.GetPageCount(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a document whose form ends before the directory header is complete.</summary>
    /// <param name="cancellationToken">Cancels the count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPageCount_FormWithoutDirectory_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Wrap(CreateForm("DJVM"u8));

        await Assert.That(() => DjvuImages.GetPageCount(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects directories that are not version 1 bundled.</summary>
    /// <param name="flags">The directory flag byte.</param>
    /// <param name="cancellationToken">Cancels the count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0x01)]
    [Arguments((byte)0x82)]
    [Arguments((byte)0x80)]
    public async Task GetPageCount_UnsupportedDirectory_ThrowsNotSupported(byte flags, CancellationToken cancellationToken)
    {
        var source = CreateDocument([flags, 0, 0]);

        await Assert.That(() => DjvuImages.GetPageCount(source, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects component offsets that are unaligned, early, past the end or at the end.</summary>
    /// <param name="kind">Which damaged offset to write.</param>
    /// <param name="cancellationToken">Cancels the count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("unaligned")]
    [Arguments("before-components")]
    [Arguments("past-end")]
    [Arguments("at-end")]
    [Arguments("not-form")]
    public async Task GetPageCount_DamagedComponentOffset_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        byte[] directory = [BundledVersionOne, 0, 1, 0, 0, 0, 0];
        var other = CreateChunk("DATA"u8, [0, 0, 0, 0]);
        var firstComponent = DocumentChunkStart + ChunkHeaderLength + directory.Length + 1;
        var source = CreateDocument(directory, other);
        var offset = kind switch
        {
            "unaligned" => (uint)firstComponent + 1,
            "before-components" => 0U,
            "past-end" => FarOffset,
            "at-end" => (uint)source.Length,
            _ => (uint)firstComponent,
        };
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(DocumentChunkStart + ChunkHeaderLength + FirstOffsetIndex), offset);

        await Assert.That(() => DjvuImages.GetPageCount(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a chunk whose declared length runs past the form.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_ChunkLengthPastForm_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var page = CreateStripedPage(0x02);
        BinaryPrimitives.WriteInt32BigEndian(page.AsSpan(ChunkHeaderLength + sizeof(uint) + sizeof(uint)), int.MaxValue);

        await Assert.That(() => DjvuImages.GetSize(Wrap(page), 0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a nonzero alignment byte between chunks.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_NonzeroAlignmentByte_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var odd = CreateChunk("ANTa"u8, [1]);
        var page = CreatePage(odd, CreateChunk("Smmr"u8, CreateStripedPayload(0x02)));
        var source = Wrap(page);
        var padding = source.AsSpan().IndexOf("ANTa"u8) + ChunkHeaderLength + 1;
        source[padding] = 1;
        var output = new byte[new ImageSize(MaskWidth, MaskRows).RedGreenBlueAlphaByteCount];

        await Assert.That(() => DjvuImages.Decode(source, 0, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Selects each page of a document with a shared component between the pages.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_ComponentBeforePage_SkipsNonPageForms(CancellationToken cancellationToken)
    {
        const ushort Width = 5;
        var shared = CreateForm("DJVI"u8);
        var page = CreateForm("DJVU"u8, CreateInformation(Width, 1));
        byte[] directory = [BundledVersionOne, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0];
        var first = DocumentChunkStart + ChunkHeaderLength + directory.Length + 1;
        BinaryPrimitives.WriteUInt32BigEndian(directory.AsSpan(FirstOffsetIndex), (uint)first);
        BinaryPrimitives.WriteUInt32BigEndian(directory.AsSpan(SecondOffsetIndex), (uint)(first + shared.Length));
        var source = CreateDocument(directory, shared, page);

        await Assert.That(DjvuImages.GetPageCount(source, cancellationToken)).IsEqualTo(1);
        await Assert.That(DjvuImages.GetSize(source, 0, cancellationToken)).IsEqualTo(new(Width, 1));
    }

    /// <summary>Wraps a directory payload and components in a multipage form.</summary>
    /// <param name="directory">The directory payload.</param>
    /// <param name="components">The chunks following the directory.</param>
    /// <returns>The document.</returns>
    private static byte[] CreateDocument(byte[] directory, params byte[][] components) =>
        Wrap(CreateForm("DJVM"u8, [CreateChunk("DIRM"u8, directory), .. components]));
}
