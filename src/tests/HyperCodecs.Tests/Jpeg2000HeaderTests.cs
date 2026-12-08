// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks main header and tile-part header parsing against crafted codestreams.</summary>
public sealed class Jpeg2000HeaderTests
{
    /// <summary>The Isot, Psot and TPsot bytes of the first tile-part, counted from SOT.</summary>
    private const int TilePartNumberOffset = Jpeg2000HeaderInput.TilePartOffset + 10;

    /// <summary>A tile-part size that is too small to hold its own headers.</summary>
    private const uint TooSmallTilePart = 5;

    /// <summary>The nonlinear Part 2 capability bits.</summary>
    private const ushort NonlinearityCapability = Jpeg2000NonlinearityMarker.Capability;

    /// <summary>The first byte of the tile index after a tile-part length.</summary>
    private const int TileIndexEnd = 0x06;

    /// <summary>The position of the length field's low byte in SOT.</summary>
    private const int PartNumberByte = 0x05;

    /// <summary>The position of the size field's low byte in SOT.</summary>
    private const int SizeByte = 0x09;

    /// <summary>The number of bytes in a whole SOT marker segment.</summary>
    private const int FullMarker = 0x0C;

    /// <summary>The position of Psot within SOT.</summary>
    private const int SizeStart = 0x06;

    /// <summary>The first byte of every marker.</summary>
    private const byte MarkerPrefix = 0xFF;

    /// <summary>The unsupported marker used for rejection tests.</summary>
    private const ushort UnknownMarker = 0xFF70;

    /// <summary>The comment marker.</summary>
    private const ushort Comment = 0xFF64;

    /// <summary>The packed packet header marker of a tile-part.</summary>
    private const ushort TilePacked = Jpeg2000Header.TilePackedPackets;

    /// <summary>The tile-part packet length marker.</summary>
    private const ushort TilePacketLengths = 0xFF58;

    /// <summary>The main-header tile-part length marker.</summary>
    private const ushort TileLengths = 0xFF55;

    /// <summary>The main-header packet length marker.</summary>
    private const ushort PacketLengths = 0xFF57;

    /// <summary>Rejects a stream that lacks the SOC and SIZ markers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSize_MissingSignature_Throws()
    {
        var data = new byte[64];

        await Assert.That(() => Jpeg2000Header.ReadSize(data)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a component with zero spacing on either axis.</summary>
    /// <param name="offset">The position of the spacing byte.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000HeaderInput.FirstPrecisionOffset + 1)]
    [Arguments(Jpeg2000HeaderInput.FirstPrecisionOffset + 2)]
    public async Task GetComponentSampling_ZeroSpacing_Throws(int offset, CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token);
        await Assert.That(Jpeg2000Header.GetComponentSampling(data, 0)).IsEqualTo(new(1, 1));
        data[offset] = 0;

        await Assert.That(() => Jpeg2000Header.GetComponentSampling(data, 0)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a wide nonlinear output is only looked for when the capability is present.</summary>
    /// <param name="capabilities">The Rsiz capability bits.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((ushort)0)]
    [Arguments(NonlinearityCapability)]
    public async Task NeedsWideSamples_PartialPrecision_ChecksNonlinearity(ushort capabilities, CancellationToken token)
    {
        const byte TwelveBits = 0x0B;
        var data = Jpeg2000HeaderInput.Baseline(token);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(Jpeg2000HeaderInput.CapabilitiesOffset), capabilities);
        data[Jpeg2000HeaderInput.FirstPrecisionOffset] = TwelveBits;
        var layout = Jpeg2000HeaderInput.Layout(data);

        await Assert.That(layout.IsFullPrecision).IsFalse();
        await Assert.That(Jpeg2000Header.NeedsWideSamples(data, layout, token)).IsFalse();
    }

    /// <summary>Reports a missing tile-part when scanning for the registration.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRegistration_NoTilePart_Throws(CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token)[..Jpeg2000HeaderInput.TilePartOffset];
        var layout = Jpeg2000HeaderInput.Layout(data);

        await Assert.That(() => Jpeg2000Header.ReadRegistration(data, layout, token)).Throws<InvalidDataException>();
    }

    /// <summary>Reports a missing tile-part in the main header.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadMainHeader_NoTilePart_Throws(CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token)[..Jpeg2000HeaderInput.TilePartOffset];
        var layout = Jpeg2000HeaderInput.Layout(data);

        await Assert.That(() => Jpeg2000Header.ReadMainHeader(data, layout, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects main-header markers that are truncated or empty.</summary>
    /// <param name="marker">The marker code.</param>
    /// <param name="length">The payload length.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TileLengths, 1)]
    [Arguments(PacketLengths, 0)]
    [Arguments(Jpeg2000HighThroughputCoding.ProfilesMarker, 0)]
    [Arguments(Jpeg2000HighThroughputCoding.ProfilesMarker, 3)]
    [Arguments(Jpeg2000Header.MainPackedPackets, 4)]
    [Arguments(Jpeg2000NonlinearityMarker.Code, 4)]
    [Arguments(Jpeg2000DecorrelationMarkers.Depths, 4)]
    [Arguments(Jpeg2000DecorrelationMarkers.Array, 4)]
    [Arguments(UnknownMarker, 4)]
    public async Task ReadMainHeader_InvalidMarker_Throws(ushort marker, int length, CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.AddMain(Jpeg2000HeaderInput.Baseline(token), marker, new byte[length]);
        var layout = Jpeg2000HeaderInput.Layout(data);

        await Assert.That(() => Jpeg2000Header.ReadMainHeader(data, layout, token)).Throws<Exception>();
    }

    /// <summary>Accepts the optional index markers and the Part 2 markers when SIZ advertises them.</summary>
    /// <param name="marker">The marker code.</param>
    /// <param name="length">The payload length.</param>
    /// <param name="capabilities">The Rsiz capability bits.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TileLengths, 2, (ushort)0)]
    [Arguments(PacketLengths, 1, (ushort)0)]
    [Arguments(Jpeg2000HighThroughputCoding.ProfilesMarker, 2, (ushort)0)]
    [Arguments(Comment, 2, (ushort)0)]
    [Arguments(Jpeg2000NonlinearityMarker.Code, 4, NonlinearityCapability)]
    [Arguments(Jpeg2000DecorrelationMarkers.Ordering, 4, Jpeg2000DecorrelationMarkers.Capability)]
    public async Task ReadMainHeader_AllowedMarker_FindsTilePart(ushort marker, int length, ushort capabilities, CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.AddMain(Jpeg2000HeaderInput.Baseline(token), marker, new byte[length]);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(Jpeg2000HeaderInput.CapabilitiesOffset), capabilities);
        var layout = Jpeg2000HeaderInput.Layout(data);

        var main = Jpeg2000Header.ReadMainHeader(data, layout, token);

        await Assert.That(main.FirstTile).IsEqualTo(Jpeg2000HeaderInput.TilePartOffset + length + Jpeg2000HeaderInput.HeaderBytes);
    }

    /// <summary>Rejects a second COD or QCD in the main header.</summary>
    /// <param name="marker">The marker code.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0xFF52)]
    [Arguments(0xFF5C)]
    public async Task ReadMainHeader_DuplicateDefault_Throws(ushort marker, CancellationToken token)
    {
        var original = Jpeg2000HeaderInput.Baseline(token);
        var length = marker == 0xFF52 ? 0x0C : 0x04;
        var start = marker == 0xFF52 ? Jpeg2000HeaderInput.CodingOffset - sizeof(ushort) : Jpeg2000HeaderInput.QuantizationOffset - sizeof(ushort);
        var data = Jpeg2000HeaderInput.Insert(original, Jpeg2000HeaderInput.TilePartOffset, original.AsSpan(start, length + sizeof(ushort)));
        var layout = Jpeg2000HeaderInput.Layout(data);

        await Assert.That(() => Jpeg2000Header.ReadMainHeader(data, layout, token)).Throws<InvalidDataException>();
    }

    /// <summary>Reads a component coding marker whose index takes two bytes.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetComponentCoding_ExtendedIndex_ReadsTheOverride(CancellationToken token)
    {
        const byte Levels = 0x01;
        const byte BlockExponent = 0x04;
        var original = Jpeg2000HeaderInput.Baseline(token);
        var segment = Jpeg2000HeaderInput.Segment(0xFF53, 0x00, 0x00, 0x00, Levels, BlockExponent, BlockExponent, 0x00, 0x01);
        var data = Jpeg2000HeaderInput.Insert(original, original.Length, segment);
        var layout = Jpeg2000HeaderInput.Layout(data);
        var main = Jpeg2000Header.ReadMainHeader(data, layout, token) with
        {
            ExtendedComponentIndices = true,
            ComponentCoding = new(default, default, 1) { Extended = new int[] { original.Length + sizeof(ushort) } },
        };

        var coding = Jpeg2000Header.GetComponentCoding(data, main, 0);

        await Assert.That(coding.Levels).IsEqualTo(Levels);
    }

    /// <summary>Rejects a coding style marker that is too short.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadMainHeader_TruncatedCodingStyle_Throws(CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token);
        var codingStart = Jpeg2000HeaderInput.CodingOffset - sizeof(ushort);
        var quantizationStart = Jpeg2000HeaderInput.QuantizationOffset - sizeof(ushort);
        byte[] stream = [.. data[..codingStart], .. Jpeg2000HeaderInput.Segment(0xFF52, 0, 0, 0, 1), .. data[quantizationStart..]];
        var layout = Jpeg2000HeaderInput.Layout(stream);

        await Assert.That(() => Jpeg2000Header.ReadMainHeader(stream, layout, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects the reserved tile-part number.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadTilePart_PartNumberReservedValue_Throws(CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token);
        data[TilePartNumberOffset] = byte.MaxValue;
        var cursor = Jpeg2000HeaderInput.TilePartOffset;

        await Assert.That(() => Jpeg2000Header.ReadTilePart(data, ref cursor, 1, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects tile-part sizes that are too small for their headers.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadTilePart_SizeTooSmall_Throws(CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(Jpeg2000HeaderInput.TilePartSizeOffset), TooSmallTilePart);
        var cursor = Jpeg2000HeaderInput.TilePartOffset;

        await Assert.That(() => Jpeg2000Header.ReadTilePart(data, ref cursor, 1, token)).Throws<InvalidDataException>();
    }

    /// <summary>Reads a part whose declared size is zero, or larger than the data, when the source can end anywhere.</summary>
    /// <param name="size">The Psot value.</param>
    /// <param name="physicalEnd">Whether the source is allowed to end early.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, true)]
    [Arguments(0x1000U, true)]
    [Arguments(0U, false)]
    public async Task ReadTilePart_ZeroOrLargeSize_ReadsToTheEnd(uint size, bool physicalEnd, CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(Jpeg2000HeaderInput.TilePartSizeOffset), size);
        var cursor = Jpeg2000HeaderInput.TilePartOffset;

        var tile = Jpeg2000Header.ReadTilePart(data, ref cursor, 1, data.Length - sizeof(ushort), physicalEnd, token);

        await Assert.That(tile.Abbreviated).IsEqualTo(physicalEnd);
        await Assert.That(cursor).IsEqualTo(data.Length - sizeof(ushort));
    }

    /// <summary>Rejects a tile-part that is larger than the data when its end is required.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadTilePart_SizeBeyondEnd_Throws(CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(Jpeg2000HeaderInput.TilePartSizeOffset), 0x1000);
        var cursor = Jpeg2000HeaderInput.TilePartOffset;

        await Assert.That(() => Jpeg2000Header.ReadTilePart(data, ref cursor, 1, data.Length - sizeof(ushort), false, token)).Throws<InvalidDataException>();
    }

    /// <summary>Reads a cut-off tile header and reports where it ended.</summary>
    /// <param name="keep">The number of bytes kept after SOT's 12-byte header.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(6)]
    public async Task ReadTilePart_CutInsideHeader_ThrowsEndOfStream(int keep, CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.AddTile(Jpeg2000HeaderInput.Baseline(token), Comment, [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08]);
        var cut = data[..(Jpeg2000HeaderInput.TileHeaderOffset + keep)];
        BinaryPrimitives.WriteUInt32BigEndian(cut.AsSpan(Jpeg2000HeaderInput.TilePartSizeOffset), 0);
        var cursor = Jpeg2000HeaderInput.TilePartOffset;

        await Assert.That(() => Jpeg2000Header.ReadTilePart(cut, ref cursor, 1, cut.Length, true, token)).Throws<EndOfStreamException>();
    }

    /// <summary>Rejects tile-header markers that are misplaced, truncated or unsupported.</summary>
    /// <param name="marker">The marker code.</param>
    /// <param name="length">The payload length.</param>
    /// <param name="capabilities">The Rsiz capability bits.</param>
    /// <param name="part">The tile-part ordinal.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TilePacked, 1, (ushort)0, (byte)0)]
    [Arguments(Jpeg2000ComponentRegistrationMarker.Code, 4, (ushort)0, (byte)0)]
    [Arguments(Jpeg2000DecorrelationMarkers.Depths, 4, (ushort)0, (byte)0)]
    [Arguments(TilePacketLengths, 0, (ushort)0, (byte)0)]
    [Arguments(UnknownMarker, 4, (ushort)0, (byte)0)]
    [Arguments(Jpeg2000NonlinearityMarker.Code, 4, (ushort)0, (byte)0)]
    [Arguments(Jpeg2000NonlinearityMarker.Code, 4, NonlinearityCapability, (byte)1)]
    [Arguments(Jpeg2000DecorrelationMarkers.Array, 4, Jpeg2000DecorrelationMarkers.Capability, (byte)1)]
    [Arguments(Jpeg2000DecorrelationMarkers.Array, 4, (ushort)0, (byte)0)]
    [Arguments(0xFF52, 4, (ushort)0, (byte)1)]
    [Arguments(0xFF53, 4, (ushort)0, (byte)1)]
    public async Task ReadTilePart_InvalidMarker_Throws(ushort marker, int length, ushort capabilities, byte part, CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.AddTile(Jpeg2000HeaderInput.Baseline(token), marker, new byte[length]);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(Jpeg2000HeaderInput.CapabilitiesOffset), capabilities);
        data[TilePartNumberOffset] = part;
        data[TilePartNumberOffset + 1] = 0;
        var cursor = Jpeg2000HeaderInput.TilePartOffset;

        await Assert.That(() => Jpeg2000Header.ReadTilePart(data, ref cursor, 1, token)).Throws<Exception>();
    }

    /// <summary>Rejects a second COD or QCD in the first tile-part header.</summary>
    /// <param name="marker">The marker code.</param>
    /// <param name="length">The segment length including its length field.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0xFF52, 0x0C)]
    [Arguments(0xFF5C, 0x04)]
    public async Task ReadTilePart_DuplicateDefault_Throws(ushort marker, int length, CancellationToken token)
    {
        var first = Jpeg2000HeaderInput.AddTile(Jpeg2000HeaderInput.Baseline(token), marker, new byte[length - sizeof(ushort)]);
        var data = Jpeg2000HeaderInput.AddTile(first, marker, new byte[length - sizeof(ushort)]);
        var cursor = Jpeg2000HeaderInput.TilePartOffset;

        await Assert.That(() => Jpeg2000Header.ReadTilePart(data, ref cursor, 1, token)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts repeated nonlinear and decorrelation markers in the first tile-part header.</summary>
    /// <param name="marker">The marker code.</param>
    /// <param name="capabilities">The Rsiz capability bits.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000NonlinearityMarker.Code, NonlinearityCapability)]
    [Arguments(Jpeg2000DecorrelationMarkers.Collection, Jpeg2000DecorrelationMarkers.Capability)]
    public async Task ReadTilePart_RepeatedPartTwoMarker_KeepsTheFirst(ushort marker, ushort capabilities, CancellationToken token)
    {
        var first = Jpeg2000HeaderInput.AddTile(Jpeg2000HeaderInput.Baseline(token), marker, [0x01, 0x02, 0x03, 0x04]);
        var data = Jpeg2000HeaderInput.AddTile(first, marker, [0x01, 0x02, 0x03, 0x04]);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(Jpeg2000HeaderInput.CapabilitiesOffset), capabilities);
        var cursor = Jpeg2000HeaderInput.TilePartOffset;

        var tile = Jpeg2000Header.ReadTilePart(data, ref cursor, 1, token);

        await Assert.That(tile.Overrides.Nonlinearity + tile.Overrides.Decorrelation).IsEqualTo(Jpeg2000HeaderInput.TileHeaderOffset);
    }

    /// <summary>Accepts a packet-length marker and a comment in a tile header.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadTilePart_PacketLengthsAndComment_AreSkipped(CancellationToken token)
    {
        var first = Jpeg2000HeaderInput.AddTile(Jpeg2000HeaderInput.Baseline(token), TilePacketLengths, [0, 1]);
        var data = Jpeg2000HeaderInput.AddTile(first, Comment, [0, 1]);
        var cursor = Jpeg2000HeaderInput.TilePartOffset;

        var tile = Jpeg2000Header.ReadTilePart(data, ref cursor, 1, token);

        await Assert.That(tile.Overrides.Coding).IsEqualTo(0);
    }

    /// <summary>Checks every way an unfinished SOT can end, and the sizes that are refused.</summary>
    /// <param name="length">The number of SOT bytes available.</param>
    /// <param name="complete">Whether the whole marker is present.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, false)]
    [Arguments(2, false)]
    [Arguments(4, false)]
    [Arguments(6, false)]
    [Arguments(8, false)]
    [Arguments(11, false)]
    [Arguments(FullMarker, true)]
    public async Task HasCompleteTileStart_PartialMarker_ReportsPresence(int length, bool complete, CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token)[Jpeg2000HeaderInput.TilePartOffset..];

        await Assert.That(Jpeg2000Header.HasCompleteTileStart(data.AsSpan(0, length), 1, out var tile)).IsEqualTo(complete);
        await Assert.That(tile).IsEqualTo(length >= TileIndexEnd ? 0 : -1);
    }

    /// <summary>Rejects a start-of-tile marker with the wrong code, length or size.</summary>
    /// <param name="length">The number of SOT bytes available.</param>
    /// <param name="offset">The byte to change.</param>
    /// <param name="value">The replacement value.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 0, (byte)0x12)]
    [Arguments(FullMarker, 1, (byte)0x91)]
    [Arguments(FullMarker, 3, (byte)0x0B)]
    [Arguments(FullMarker, PartNumberByte, (byte)1)]
    [Arguments(FullMarker, SizeByte, (byte)1)]
    public async Task HasCompleteTileStart_InvalidMarker_Throws(int length, int offset, byte value, CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token)[Jpeg2000HeaderInput.TilePartOffset..][..length];
        data[offset] = value;
        if (offset == PartNumberByte)
        {
            data[4] = 0;
        }

        if (offset == SizeByte)
        {
            data[6] = 0;
            data[7] = 0;
            data[8] = 0;
        }

        await Assert.That(() => Jpeg2000Header.HasCompleteTileStart(data, 1, out _)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts a lone marker prefix, and a zero size.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task HasCompleteTileStart_ZeroSize_IsComplete(CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token)[Jpeg2000HeaderInput.TilePartOffset..][..FullMarker];
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(SizeStart), 0);

        await Assert.That(Jpeg2000Header.HasCompleteTileStart(data, 1, out _)).IsTrue();
        await Assert.That(Jpeg2000Header.HasCompleteTileStart([MarkerPrefix], 1, out _)).IsFalse();
    }

    /// <summary>Resolves the tile defaults with the overload that owns no reusable tables.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ResolveTileDefaults_NoOverrides_KeepsTheMainSettings(CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token);
        var layout = Jpeg2000HeaderInput.Layout(data);
        var main = Jpeg2000Header.ReadMainHeader(data, layout, token);

        var resolved = Jpeg2000Header.ResolveTileDefaults(data, main, default, layout.Components, token);

        await Assert.That(resolved.QuantizationOffset).IsEqualTo(main.QuantizationOffset);
    }

    /// <summary>Returns no payload for lengthless markers and the segment for others.</summary>
    /// <param name="marker">The marker code.</param>
    /// <param name="length">The expected payload length.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0xFF30, 0)]
    [Arguments(0xFF3F, 0)]
    [Arguments(Comment, 2)]
    public async Task ReadHeaderParameter_ReservedMarker_HasNoPayload(ushort marker, int length)
    {
        var data = Jpeg2000HeaderInput.Segment(marker, new byte[length]);
        var cursor = 0;

        var parameterLength = Jpeg2000Header.ReadHeaderParameter(data, ref cursor, out var read).Length;

        await Assert.That(read).IsEqualTo(marker);
        await Assert.That(parameterLength).IsEqualTo(length);
    }

    /// <summary>Rejects a codestream whose final marker is not EOC or is not last.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ValidateEnd_WrongMarker_Throws(CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token);
        var early = data.Length - sizeof(ushort) - 1;
        data[^1] = 0xD8;

        await Assert.That(() => Jpeg2000Header.ValidateEnd(data, data.Length - sizeof(ushort))).Throws<InvalidDataException>();
        await Assert.That(() => Jpeg2000Header.ValidateEnd(data, early)).Throws<InvalidDataException>();
    }

    /// <summary>Recognizes only a complete EOC marker at the end.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task HasEndMarker_ShortOrOtherMarker_IsFalse()
    {
        await Assert.That(Jpeg2000Header.HasEndMarker([MarkerPrefix])).IsFalse();
        await Assert.That(Jpeg2000Header.HasEndMarker([MarkerPrefix, 0xD8])).IsFalse();
        await Assert.That(Jpeg2000Header.HasEndMarker([MarkerPrefix, 0xD9])).IsTrue();
    }

    /// <summary>Rejects layouts that exceed the selected path.</summary>
    /// <param name="components">The declared component count.</param>
    /// <param name="validated">Whether native precision was validated.</param>
    /// <param name="full">Whether all components are eight-bit.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(33, true, true)]
    [Arguments(5, false, true)]
    [Arguments(3, false, false)]
    public async Task ReadMainHeader_UnsupportedLayout_Throws(int components, bool validated, bool full, CancellationToken token)
    {
        var data = Jpeg2000HeaderInput.Baseline(token);
        var layout = Jpeg2000HeaderInput.Layout(data) with { Components = components, IsFullPrecision = full };

        await Assert.That(() => Jpeg2000Header.ReadMainHeader(data, layout, validated, token)).Throws<NotSupportedException>();
    }
}
