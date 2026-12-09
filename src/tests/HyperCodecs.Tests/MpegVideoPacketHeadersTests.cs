// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests the order and combinations of headers that an MPEG video packet may hold before its slices.</summary>
public sealed class MpegVideoPacketHeadersTests
{
    /// <summary>The start code of a sequence header.</summary>
    private const byte SequenceCode = 0xB3;

    /// <summary>The start code of an extension.</summary>
    private const byte ExtensionCode = 0xB5;

    /// <summary>The start code of a picture header.</summary>
    private const byte PictureCode = 0x00;

    /// <summary>The side of the test pictures.</summary>
    private const int Side = 16;

    /// <summary>The bytes of the quantization matrices.</summary>
    private const int MatrixBytes = 256;

    /// <summary>The sequence header of a 16 by 16 sequence.</summary>
    private static readonly byte[] SequenceHeader = [0x01, 0x00, 0x10, 0x13, 0x00, 0x00, 0x60, 0xA0];

    /// <summary>The sequence extension of an interlaced sequence.</summary>
    private static readonly byte[] InterlacedExtension = [0x14, 0x82, 0x00, 0x01, 0x00, 0x00];

    /// <summary>The sequence extension with the reserved chroma format.</summary>
    private static readonly byte[] ReservedChromaExtension = [0x14, 0x80, 0x00, 0x01, 0x00, 0x00];

    /// <summary>The sequence extension of a progressive sequence.</summary>
    private static readonly byte[] ProgressiveExtension = [0x14, 0x8A, 0x00, 0x01, 0x00, 0x00];

    /// <summary>The sequence extension of a low-delay sequence.</summary>
    private static readonly byte[] LowDelayExtension = [0x14, 0x82, 0x00, 0x01, 0x00, 0x80];

    /// <summary>The header of an intra picture.</summary>
    private static readonly byte[] IntraPicture = [0x00, 0x0F, 0xFF, 0xF8];

    /// <summary>The header of a bidirectional picture.</summary>
    private static readonly byte[] BidirectionalPicture = [0x00, 0x1F, 0xFF, 0xFF, 0xF8];

    /// <summary>The coding extension of a top field.</summary>
    private static readonly byte[] TopField = [0x8F, 0xFF, 0xF1, 0x00, 0x00];

    /// <summary>The coding extension of a frame.</summary>
    private static readonly byte[] FramePicture = [0x8F, 0xFF, 0xF3, 0x00, 0x00];

    /// <summary>The scalable extension.</summary>
    private static readonly byte[] ScalableExtension = [0x50, 0x00, 0x00, 0x00];

    /// <summary>The identifier of the quantization matrix extension and enough bytes after it.</summary>
    private static readonly byte[] MatrixExtension = [0x30, 0x00];

    /// <summary>Gets extensions that cannot follow a plain MPEG-1 sequence header.</summary>
    /// <returns>The extension payloads.</returns>
    public static IEnumerable<Func<byte[]>> StrayExtensions()
    {
        yield return static () => FramePicture;
        yield return static () => MatrixExtension;
    }

    /// <summary>Checks that a sequence header after the picture header is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SequenceHeaderAfterThePicture_ThrowsInvalidData() =>
        await Assert.That(static () => Run(new(PictureCode, IntraPicture), new(SequenceCode, SequenceHeader))).ThrowsExactly<InvalidDataException>();

    /// <summary>Checks that a sequence extension with the reserved chroma format is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ReservedChromaFormat_ThrowsInvalidData() =>
        await Assert.That(static () => Run(new(SequenceCode, SequenceHeader), new(ExtensionCode, ReservedChromaExtension))).ThrowsExactly<InvalidDataException>();

    /// <summary>Checks that a low-delay sequence refuses a bidirectional picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSlicePlan_LowDelaySequenceWithABPicture_ThrowsInvalidData() =>
        await Assert.That(static () => Run(new(SequenceCode, SequenceHeader), new(ExtensionCode, LowDelayExtension), new(PictureCode, BidirectionalPicture), new(ExtensionCode, FramePicture)))
            .ThrowsExactly<InvalidDataException>();

    /// <summary>Checks that a progressive sequence refuses a field picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSlicePlan_ProgressiveSequenceWithAField_ThrowsInvalidData() =>
        await Assert.That(static () => Run(new(SequenceCode, SequenceHeader), new(ExtensionCode, ProgressiveExtension), new(PictureCode, IntraPicture), new(ExtensionCode, TopField)))
            .ThrowsExactly<InvalidDataException>();

    /// <summary>Checks that a scalable extension is not supported.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ScalableExtension_ThrowsNotSupported() =>
        await Assert.That(static () => Run(new(SequenceCode, SequenceHeader), new(ExtensionCode, InterlacedExtension), new(ExtensionCode, ScalableExtension))).ThrowsExactly<NotSupportedException>();

    /// <summary>Checks that extensions with no header to belong to are refused.</summary>
    /// <param name="extension">The extension payload.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(StrayExtensions))]
    public async Task Read_ExtensionWithoutItsHeader_ThrowsInvalidData(byte[] extension) =>
        await Assert.That(() => Run(new(SequenceCode, SequenceHeader), new(ExtensionCode, extension))).ThrowsExactly<InvalidDataException>();

    /// <summary>Checks that a second picture header in one packet is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SecondPictureHeader_ThrowsInvalidData() =>
        await Assert.That(static () => Run(new(SequenceCode, SequenceHeader), new(PictureCode, IntraPicture), new(PictureCode, IntraPicture))).ThrowsExactly<InvalidDataException>();

    /// <summary>Checks that a sequence extension that does not follow a plain sequence header is refused or ignored in the right places.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SequenceExtensionOutOfPlace_ThrowsInvalidData()
    {
        await Assert.That(static () => Run([new(ExtensionCode, InterlacedExtension)])).ThrowsExactly<InvalidDataException>();
        await Assert.That(static () => Run(new(SequenceCode, SequenceHeader), new(PictureCode, IntraPicture), new(ExtensionCode, InterlacedExtension))).ThrowsExactly<InvalidDataException>();
        await Assert.That(static () => Run(new(SequenceCode, SequenceHeader), new(ExtensionCode, InterlacedExtension), new(ExtensionCode, InterlacedExtension))).ThrowsExactly<InvalidDataException>();
    }

    /// <summary>Reads headers into a state and then asks for the slice plan.</summary>
    /// <param name="packets">The headers, in the order they come.</param>
    private static void Run(params HeaderPacket[] packets)
    {
        var headers = new MpegVideoPacketHeaders(default);
        Span<byte> matrices = stackalloc byte[MatrixBytes];
        foreach (var packet in packets)
        {
            headers.Read(packet.Marker, packet.Payload, matrices, CancellationToken.None);
        }

        _ = headers.GetSlicePlan(new(0, MediaTrackKind.Video, MediaCodec.Mpeg2Video, 0, 0, 0, Side, Side, default));
    }
}
