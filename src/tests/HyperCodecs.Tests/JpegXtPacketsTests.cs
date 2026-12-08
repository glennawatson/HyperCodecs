// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.TestImages;

namespace HyperCodecs.Tests;

/// <summary>Checks the APP11 packet headers of JPEG XT boxes.</summary>
public sealed class JpegXtPacketsTests
{
    /// <summary>The first fragment sequence number.</summary>
    private const uint FirstSequence = 1;

    /// <summary>The box instance that is not allowed.</summary>
    private const ushort ReservedInstance = 0;

    /// <summary>The size of the declared payload that is smaller than the packet carries.</summary>
    private const int DeclaredBytes = 2;

    /// <summary>A box length that exceeds the codestream.</summary>
    private const uint HugeLength = 0x7FFFFFFF;

    /// <summary>A box length shorter than its own header.</summary>
    private const uint TinyLength = 4;

    /// <summary>The marker length of an extended-length packet holding three payload bytes.</summary>
    private const ulong ExtendedBoxLength = 19;

    /// <summary>The marker segment bytes of a payload that is long enough for an extended header.</summary>
    private static readonly byte[] Payload = [1, 2, 3, 4];

    /// <summary>Gets the first eight bytes of a packet header.</summary>
    private static ReadOnlySpan<byte> ShortHeader => "JP\0\u0001\0\0\0\u0001"u8;

    /// <summary>Supplies packets that carry an invalid header.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXtCodestreamCase>> InvalidPackets()
    {
        yield return static () => new("truncated header", Codestream(JpegXtRawSegments.Segment(JpegXtRawSegments.Application11, ShortHeader)));
        yield return static () => new("instance zero", Codestream(JpegXtTestImages.Packet("ALFA"u8, Payload, Payload.Length, FirstSequence, ReservedInstance)));
        yield return static () => new("sequence zero", Codestream(JpegXtTestImages.Packet("ALFA"u8, Payload, Payload.Length, 0)));
        yield return static () => new("truncated extended length", Codestream(WithLength(1)));
        yield return static () => new("length below its own header", Codestream(WithLength(TinyLength)));
        yield return static () => new("length beyond the codestream", Codestream(WithLength(HugeLength)));
        yield return static () => new("payload beyond the declared length", Codestream(JpegXtTestImages.Packet("ALFA"u8, Payload, DeclaredBytes, FirstSequence)));
    }

    /// <summary>Rejects packets with an invalid header.</summary>
    /// <param name="codestream">The case.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidPackets))]
    public async Task IsExtended_InvalidPacket_ThrowsInvalidData(JpegXtCodestreamCase codestream, CancellationToken cancellationToken) =>
        await Assert.That(() => JpegXtImages.IsExtended(codestream.Codestream, cancellationToken)).Throws<InvalidDataException>();

    /// <summary>Ignores boxes that do not affect decoding.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task IsExtended_UnknownBoxType_ReturnsFalse(CancellationToken cancellationToken) =>
        await Assert.That(JpegXtImages.IsExtended(Codestream(JpegXtTestImages.Packet("XXXX"u8, Payload)), cancellationToken)).IsFalse();

    /// <summary>Accepts boxes whose length uses the extended field.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task IsExtended_ExtendedLengthPacket_ReturnsTrue(CancellationToken cancellationToken) =>
        await Assert.That(JpegXtImages.IsExtended(Codestream(JpegXtRawSegments.ExtendedPacket("ALFA"u8, Payload.AsSpan(0, Payload.Length - 1), ExtendedBoxLength)), cancellationToken)).IsTrue();

    /// <summary>Builds a base image with one marker after the start-of-image marker.</summary>
    /// <param name="marker">The marker segment.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Codestream(byte[] marker) =>
        JpegXtTestImages.Insert(JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, CancellationToken.None), [marker]);

    /// <summary>Builds a packet whose box length field is replaced.</summary>
    /// <param name="length">The declared box length.</param>
    /// <returns>The marker segment.</returns>
    private static byte[] WithLength(uint length)
    {
        var marker = JpegXtTestImages.Packet("ALFA"u8, Payload);
        BinaryPrimitives.WriteUInt32BigEndian(marker.AsSpan(JpegXtRawSegments.BoxLengthOffset), length);
        return marker;
    }
}
