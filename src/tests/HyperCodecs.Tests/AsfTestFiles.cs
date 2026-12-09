// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using HyperCodecs.Containers.Asf;

namespace HyperCodecs.Tests;

/// <summary>Builds small ASF files and their parts for tests.</summary>
internal static class AsfTestFiles
{
    /// <summary>The bytes of every data packet in the standard files.</summary>
    internal const int PacketSize = 256;

    /// <summary>The WAVE format tag of uncompressed sound.</summary>
    internal const int PcmTag = 1;

    /// <summary>The WAVE format tag of MPEG Layer III sound.</summary>
    internal const int Mp3Tag = 0x55;

    /// <summary>The bytes of a BITMAPINFOHEADER.</summary>
    internal const int BitmapHeaderLength = 40;

    /// <summary>The bytes of a WAVEFORMATEX before its extra bytes.</summary>
    internal const int WaveFormatLength = 18;

    /// <summary>The bytes of a stream properties object's data before its type-specific data.</summary>
    internal const int StreamFixedLength = 54;

    /// <summary>The bytes of an extended stream properties object's data.</summary>
    internal const int ExtendedStreamLength = 64;

    /// <summary>The high bit of a payload's stream byte, which marks a key frame.</summary>
    internal const int KeyBit = 0x80;

    /// <summary>The bytes of a data object before its first packet.</summary>
    internal const int DataPrefixLength = 50;

    /// <summary>The bytes of a header object before its sub-objects.</summary>
    internal const int HeaderPrefixLength = 30;

    /// <summary>The bytes of a header extension object's data before its sub-objects.</summary>
    internal const int ExtensionPrefixLength = 22;

    /// <summary>The bytes of a payload's fixed fields before its replicated data length: stream, object number and offset.</summary>
    internal const int PayloadLeadLength = 6;

    /// <summary>The stream number of the standard files' sound stream, which is track 0.</summary>
    internal const int AudioNumber = 1;

    /// <summary>The stream number of the standard files' picture stream, which is track 1.</summary>
    internal const int VideoNumber = 2;

    /// <summary>The sample rate of the standard files' sound, with one 16-bit channel.</summary>
    internal const int SampleRate = 8000;

    /// <summary>The average bytes a second of the standard files' sound.</summary>
    internal const int BytesPerSecond = 16_000;

    /// <summary>The play duration in milliseconds the standard files state.</summary>
    internal const int StandardPlayMilliseconds = 1000;

    /// <summary>The width and height of the standard files' pictures.</summary>
    internal const int PictureSize = 16;

    /// <summary>The bytes an error correction block takes in a packet: its flags and two bytes of data.</summary>
    private const int ErrorCorrectionLength = 3;

    /// <summary>The error correction flags of a packet with two bytes of error correction data.</summary>
    private const int ErrorCorrectionFlags = 0x82;

    /// <summary>The bytes before a packet's payloads when it has no error correction, stated length or stated padding: two flag bytes, send time and duration.</summary>
    private const int MinimumHeaderLength = 8;

    /// <summary>The bytes of a word.</summary>
    private const int WordLength = 2;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The length type that codes a field in a word.</summary>
    private const int WordType = 2;

    /// <summary>The bits the padding length type is shifted up by.</summary>
    private const int PaddingTypeShift = 3;

    /// <summary>The bits the packet length type is shifted up by.</summary>
    private const int PacketLengthTypeShift = 5;

    /// <summary>The bits the payload length type is shifted up by.</summary>
    private const int PayloadLengthTypeShift = 6;

    /// <summary>The property flags the packets use: a byte of replicated data length, a double word offset, a byte object number and a byte stream number.</summary>
    private const int PropertyFlags = 0x5D;

    /// <summary>The 100 nanosecond units in a millisecond.</summary>
    private const long UnitsPerMillisecond = 10_000;

    /// <summary>The file properties flag of a seekable file.</summary>
    private const uint SeekableFlag = 2;

    /// <summary>The first reserved byte of a header object.</summary>
    private const int HeaderReservedOne = 1;

    /// <summary>The second reserved byte of a header object.</summary>
    private const int HeaderReservedTwo = 2;

    /// <summary>The reserved word of a header extension object.</summary>
    private const int ExtensionReserved = 6;

    /// <summary>The reserved word of a data object.</summary>
    private const int DataReserved = 0x0101;

    /// <summary>The bytes of a file properties object's data before the play duration.</summary>
    private const int FilePropertiesLead = 40;

    /// <summary>The bits in a sample of the test sound.</summary>
    private const int SampleBits = 16;

    /// <summary>The bits in a pixel of the test pictures.</summary>
    private const int PixelBits = 24;

    /// <summary>The bytes of a BITMAPINFOHEADER after its compression code.</summary>
    private const int BitmapTailLength = 20;

    /// <summary>The bytes of an extended stream properties object's bitrate and buffer fields.</summary>
    private const int ExtendedBufferLength = 32;

    /// <summary>The bytes of the Format Data Size field and the reserved byte of a picture stream's type-specific data.</summary>
    private const int VideoReserved = 2;

    /// <summary>Gets the bytes of a whole file.</summary>
    /// <param name="parts">The header object, data object and any objects after it, in order.</param>
    /// <returns>The file.</returns>
    internal static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(static part => part)];

    /// <summary>Builds the header of the standard files: one second, no preroll, equal packets, 8 kHz mono sound as stream 1 and 16 by 16 Motion JPEG pictures as stream 2.</summary>
    /// <param name="extra">Sub-objects to add after the streams.</param>
    /// <returns>The header object.</returns>
    internal static byte[] StandardHeader(params byte[][] extra) => Header(
        [FileProperties(StandardPlayMilliseconds), AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, []), VideoStream(VideoNumber, "MJPG", PictureSize, PictureSize, []), .. extra]);

    /// <summary>Builds a file with the standard header, a data object of the packets and any objects after it.</summary>
    /// <param name="packets">The packets.</param>
    /// <returns>The file.</returns>
    internal static byte[] Standard(params byte[][] packets) => Join(StandardHeader(), DataObject(packets));

    /// <summary>Changes the size an object states.</summary>
    /// <param name="objectBytes">The object.</param>
    /// <param name="size">The size to state.</param>
    /// <returns>A copy of the object.</returns>
    internal static byte[] WithObjectSize(byte[] objectBytes, long size)
    {
        var changed = (byte[])objectBytes.Clone();
        BinaryPrimitives.WriteInt64LittleEndian(changed.AsSpan(AsfObjectHeader.GuidLength), size);
        return changed;
    }

    /// <summary>Changes the length field of a payload built for a packet of several payloads.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="length">The length to state.</param>
    /// <returns>A copy of the payload.</returns>
    internal static byte[] WithLength(byte[] payload, int length)
    {
        var changed = (byte[])payload.Clone();
        changed[PayloadLengthAt(changed)] = (byte)length;
        changed[PayloadLengthAt(changed) + 1] = (byte)(length >> ByteBits);
        return changed;
    }

    /// <summary>Builds a header object.</summary>
    /// <param name="children">The sub-objects.</param>
    /// <returns>The object.</returns>
    internal static byte[] Header(params byte[][] children) =>
        AsfTestWriter.Object(AsfGuids.Header, new AsfTestWriter().AppendDoubleWord((uint)children.Length).AppendByte(HeaderReservedOne).AppendByte(HeaderReservedTwo).Bytes(Join(children)).ToArray());

    /// <summary>Builds a file properties object.</summary>
    /// <param name="playMilliseconds">The play duration in milliseconds, preroll included.</param>
    /// <param name="prerollMilliseconds">The preroll in milliseconds.</param>
    /// <param name="minimumPacketSize">The smallest packet size.</param>
    /// <param name="maximumPacketSize">The largest packet size.</param>
    /// <returns>The object.</returns>
    internal static byte[] FileProperties(long playMilliseconds, long prerollMilliseconds, int minimumPacketSize, int maximumPacketSize) =>
        AsfTestWriter.Object(
            AsfGuids.FileProperties,
            new AsfTestWriter()
                .Zeros(FilePropertiesLead).AppendQuadWord((ulong)(playMilliseconds * UnitsPerMillisecond)).AppendQuadWord(0).AppendQuadWord((ulong)prerollMilliseconds)
                .AppendDoubleWord(SeekableFlag).AppendDoubleWord((uint)minimumPacketSize).AppendDoubleWord((uint)maximumPacketSize).AppendDoubleWord(0).ToArray());

    /// <summary>Builds a file properties object for files of equal packets of the standard size with no preroll.</summary>
    /// <param name="playMilliseconds">The play duration in milliseconds.</param>
    /// <returns>The object.</returns>
    internal static byte[] FileProperties(long playMilliseconds) => FileProperties(playMilliseconds, 0, PacketSize, PacketSize);

    /// <summary>Builds a stream properties object around type-specific data.</summary>
    /// <param name="type">The stream type identifier.</param>
    /// <param name="number">The stream number.</param>
    /// <param name="specific">The type-specific data.</param>
    /// <param name="flagBits">Bits to set in the flags besides the stream number, such as the encrypted bit.</param>
    /// <returns>The object.</returns>
    internal static byte[] StreamObject(Guid type, int number, byte[] specific, int flagBits) =>
        AsfTestWriter.Object(
            AsfGuids.StreamProperties,
            new AsfTestWriter()
                .Bytes(type.ToByteArray(false)).Zeros(AsfObjectHeader.GuidLength).AppendQuadWord(0)
                .AppendDoubleWord((uint)specific.Length).AppendDoubleWord(0).AppendWord(number | flagBits).AppendDoubleWord(0).Bytes(specific).ToArray());

    /// <summary>Builds a sound stream.</summary>
    /// <param name="number">The stream number.</param>
    /// <param name="tag">The WAVE format tag.</param>
    /// <param name="channels">The channel count.</param>
    /// <param name="rate">The sample rate.</param>
    /// <param name="bytesPerSecond">The average bytes a second.</param>
    /// <param name="extra">The format's extra bytes.</param>
    /// <returns>The object.</returns>
    internal static byte[] AudioStream(int number, int tag, int channels, int rate, int bytesPerSecond, byte[] extra) =>
        StreamObject(AsfGuids.AudioMedia, number, WaveFormat(tag, channels, rate, bytesPerSecond, extra), 0);

    /// <summary>Builds a WAVEFORMATEX.</summary>
    /// <param name="tag">The WAVE format tag.</param>
    /// <param name="channels">The channel count.</param>
    /// <param name="rate">The sample rate.</param>
    /// <param name="bytesPerSecond">The average bytes a second.</param>
    /// <param name="extra">The format's extra bytes.</param>
    /// <returns>The format.</returns>
    internal static byte[] WaveFormat(int tag, int channels, int rate, int bytesPerSecond, byte[] extra) =>
        new AsfTestWriter().AppendWord(tag).AppendWord(channels).AppendDoubleWord((uint)rate).AppendDoubleWord((uint)bytesPerSecond).AppendWord(channels * WordLength).AppendWord(SampleBits)
            .AppendWord(extra.Length).Bytes(extra).ToArray();

    /// <summary>Builds a picture stream.</summary>
    /// <param name="number">The stream number.</param>
    /// <param name="code">The four-character compression code.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels, negative for rows stored top first.</param>
    /// <param name="extra">The bytes after the BITMAPINFOHEADER.</param>
    /// <returns>The object.</returns>
    internal static byte[] VideoStream(int number, string code, int width, int height, byte[] extra) =>
        StreamObject(AsfGuids.VideoMedia, number, VideoFormat(code, width, height, extra), 0);

    /// <summary>Builds the type-specific data of a picture stream.</summary>
    /// <param name="code">The four-character compression code.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="extra">The bytes after the BITMAPINFOHEADER.</param>
    /// <returns>The data.</returns>
    internal static byte[] VideoFormat(string code, int width, int height, byte[] extra) =>
        new AsfTestWriter()
            .AppendDoubleWord((uint)width).AppendDoubleWord((uint)Math.Abs(height)).AppendByte(VideoReserved).AppendWord(BitmapHeaderLength + extra.Length)
            .AppendDoubleWord(BitmapHeaderLength).AppendDoubleWord((uint)width).AppendDoubleWord((uint)height).AppendWord(1)
                .AppendWord(PixelBits).Bytes(Encoding.ASCII.GetBytes(code)).Zeros(BitmapTailLength).Bytes(extra).ToArray();

    /// <summary>Builds an extended stream properties object.</summary>
    /// <param name="number">The stream number.</param>
    /// <param name="frameMilliseconds">The average time of a frame in milliseconds.</param>
    /// <returns>The object.</returns>
    internal static byte[] ExtendedStream(int number, long frameMilliseconds) =>
        AsfTestWriter.Object(
            AsfGuids.ExtendedStreamProperties,
            new AsfTestWriter().AppendQuadWord(0).AppendQuadWord(0).Zeros(ExtendedBufferLength).AppendWord(number).AppendWord(0)
                .AppendQuadWord((ulong)(frameMilliseconds * UnitsPerMillisecond)).AppendWord(0).AppendWord(0).ToArray());

    /// <summary>Builds a header extension object.</summary>
    /// <param name="children">The sub-objects.</param>
    /// <returns>The object.</returns>
    internal static byte[] HeaderExtension(params byte[][] children)
    {
        var data = Join(children);
        return AsfTestWriter.Object(AsfGuids.HeaderExtension, new AsfTestWriter().Zeros(AsfObjectHeader.GuidLength).AppendWord(ExtensionReserved)
            .AppendDoubleWord((uint)data.Length).Bytes(data).ToArray());
    }

    /// <summary>Builds a data object.</summary>
    /// <param name="declaredPackets">The packet count to state.</param>
    /// <param name="packets">The packets.</param>
    /// <returns>The object.</returns>
    internal static byte[] DataObject(long declaredPackets, params byte[][] packets) =>
        AsfTestWriter.Object(AsfGuids.Data, new AsfTestWriter().Zeros(AsfObjectHeader.GuidLength).AppendQuadWord((ulong)declaredPackets).AppendWord(DataReserved).Bytes(Join(packets)).ToArray());

    /// <summary>Builds a data object that states how many packets it holds.</summary>
    /// <param name="packets">The packets.</param>
    /// <returns>The object.</returns>
    internal static byte[] DataObject(params byte[][] packets) => DataObject(packets.Length, packets);

    /// <summary>Builds a payload.</summary>
    /// <param name="stream">The stream number.</param>
    /// <param name="key">Whether the object is a key frame.</param>
    /// <param name="objectNumber">The object number.</param>
    /// <param name="offset">Where the data lies in the object.</param>
    /// <param name="replicated">The replicated data.</param>
    /// <param name="data">The data.</param>
    /// <returns>The payload, with a length field for packets of several payloads.</returns>
    internal static byte[] PayloadWith(int stream, bool key, int objectNumber, uint offset, byte[] replicated, byte[] data) =>
        new AsfTestWriter().AppendByte(stream | (key ? KeyBit : 0)).AppendByte(objectNumber).AppendDoubleWord(offset).AppendByte(replicated.Length).Bytes(replicated)
            .AppendWord(data.Length).Bytes(data).ToArray();

    /// <summary>Builds a payload that holds a part of an object, with the usual eight bytes of replicated data.</summary>
    /// <param name="stream">The stream number.</param>
    /// <param name="key">Whether the object is a key frame.</param>
    /// <param name="objectNumber">The object number.</param>
    /// <param name="offset">Where the data lies in the object.</param>
    /// <param name="objectSize">The bytes in the whole object.</param>
    /// <param name="timeMilliseconds">The object's presentation time.</param>
    /// <param name="data">The data.</param>
    /// <returns>The payload, with a length field for packets of several payloads.</returns>
    internal static byte[] Payload(int stream, bool key, int objectNumber, uint offset, int objectSize, int timeMilliseconds, byte[] data) =>
        PayloadWith(stream, key, objectNumber, offset, new AsfTestWriter().AppendDoubleWord((uint)objectSize).AppendDoubleWord((uint)timeMilliseconds).ToArray(), data);

    /// <summary>Builds a payload that holds a whole object.</summary>
    /// <param name="stream">The stream number.</param>
    /// <param name="key">Whether the object is a key frame.</param>
    /// <param name="objectNumber">The object number.</param>
    /// <param name="timeMilliseconds">The object's presentation time.</param>
    /// <param name="data">The data.</param>
    /// <returns>The payload, with a length field for packets of several payloads.</returns>
    internal static byte[] Whole(int stream, bool key, int objectNumber, int timeMilliseconds, byte[] data) => Payload(stream, key, objectNumber, 0, data.Length, timeMilliseconds, data);

    /// <summary>Builds a compressed payload: sub-payloads that each hold a whole object.</summary>
    /// <param name="stream">The stream number.</param>
    /// <param name="key">Whether the objects are key frames.</param>
    /// <param name="firstObjectNumber">The first object's number.</param>
    /// <param name="firstTimeMilliseconds">The first object's presentation time.</param>
    /// <param name="delta">The milliseconds between objects.</param>
    /// <param name="pieces">The data of each object.</param>
    /// <returns>The payload, with a length field for packets of several payloads.</returns>
    internal static byte[] Compressed(int stream, bool key, int firstObjectNumber, uint firstTimeMilliseconds, int delta, params byte[][] pieces)
    {
        var data = new AsfTestWriter();
        foreach (var piece in pieces)
        {
            _ = data.AppendByte(piece.Length).Bytes(piece);
        }

        return PayloadWith(stream, key, firstObjectNumber, firstTimeMilliseconds, [(byte)delta], data.ToArray());
    }

    /// <summary>Builds a data packet.</summary>
    /// <param name="layout">How the packet is laid out.</param>
    /// <param name="payloads">The payloads, built with a length field.</param>
    /// <returns>The packet, padded to its size.</returns>
    /// <exception cref="InvalidOperationException">The payloads do not fit.</exception>
    internal static byte[] Packet(in AsfTestPacketLayout layout, params byte[][] payloads)
    {
        var body = PayloadBytes(layout, payloads);
        var padding = layout.Size - PacketHeaderLength(layout) - body.Length;
        if (padding < 0)
        {
            throw new InvalidOperationException("The payloads do not fit in the packet.");
        }

        return PacketHeader(layout, padding).Bytes(body).Zeros(padding).ToArray();
    }

    /// <summary>Builds a simple index object.</summary>
    /// <param name="intervalMilliseconds">The time between entries in milliseconds.</param>
    /// <param name="packetNumbers">The packet number of each entry; <see cref="uint.MaxValue"/> marks a step with no packet.</param>
    /// <returns>The object.</returns>
    internal static byte[] SimpleIndex(long intervalMilliseconds, params uint[] packetNumbers)
    {
        var body = new AsfTestWriter().Zeros(AsfObjectHeader.GuidLength).AppendQuadWord((ulong)(intervalMilliseconds * UnitsPerMillisecond)).AppendDoubleWord(0)
            .AppendDoubleWord((uint)packetNumbers.Length);
        foreach (var number in packetNumbers)
        {
            _ = body.AppendDoubleWord(number).AppendWord(1);
        }

        return AsfTestWriter.Object(AsfGuids.SimpleIndex, body.ToArray());
    }

    /// <summary>Builds an index object with one specifier and one block.</summary>
    /// <param name="intervalMilliseconds">The time between entries in milliseconds.</param>
    /// <param name="stream">The stream number the specifier covers.</param>
    /// <param name="indexType">The index type of the specifier.</param>
    /// <param name="blockPosition">The block position the entry offsets add to.</param>
    /// <param name="offsets">The offset of each entry; <see cref="uint.MaxValue"/> marks a step with no packet.</param>
    /// <returns>The object.</returns>
    internal static byte[] IndexObject(int intervalMilliseconds, int stream, int indexType, long blockPosition, params uint[] offsets)
    {
        var body = new AsfTestWriter().AppendDoubleWord((uint)intervalMilliseconds).AppendWord(1).AppendDoubleWord(1).AppendWord(stream).AppendWord(indexType)
            .AppendDoubleWord((uint)offsets.Length).AppendQuadWord((ulong)blockPosition);
        foreach (var offset in offsets)
        {
            _ = body.AppendDoubleWord(offset);
        }

        return AsfTestWriter.Object(AsfGuids.Index, body.ToArray());
    }

    /// <summary>Builds an index object from specifiers and blocks.</summary>
    /// <param name="intervalMilliseconds">The time between entries in milliseconds.</param>
    /// <param name="declaredBlocks">The block count to state.</param>
    /// <param name="specifiers">The index specifiers.</param>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The object.</returns>
    internal static byte[] IndexBlocks(int intervalMilliseconds, int declaredBlocks, AsfTestIndexSpecifier[] specifiers, params AsfTestIndexBlock[] blocks)
    {
        var body = new AsfTestWriter().AppendDoubleWord((uint)intervalMilliseconds).AppendWord(specifiers.Length).AppendDoubleWord((uint)declaredBlocks);
        foreach (var specifier in specifiers)
        {
            _ = body.AppendWord(specifier.Stream).AppendWord(specifier.IndexType);
        }

        foreach (var block in blocks)
        {
            _ = body.AppendDoubleWord((uint)(block.DeclaredCount < 0 ? block.Entries.Length / Math.Max(specifiers.Length, 1) : block.DeclaredCount));
            foreach (var position in block.Positions)
            {
                _ = body.AppendQuadWord((ulong)position);
            }

            foreach (var entry in block.Entries)
            {
                _ = body.AppendDoubleWord(entry);
            }
        }

        return AsfTestWriter.Object(AsfGuids.Index, body.ToArray());
    }

    /// <summary>Changes a double word in an object.</summary>
    /// <param name="objectBytes">The object.</param>
    /// <param name="index">The offset of the double word.</param>
    /// <param name="value">The value to write.</param>
    /// <returns>A copy of the object.</returns>
    internal static byte[] WithDoubleWord(byte[] objectBytes, int index, uint value)
    {
        var changed = (byte[])objectBytes.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(changed.AsSpan(index), value);
        return changed;
    }

    /// <summary>Gets the offset of the replicated data length in a payload, which a packet of one payload uses to take out the payload length field.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns>The offset of the payload length field.</returns>
    internal static int PayloadLengthAt(byte[] payload) => PayloadLeadLength + 1 + payload[PayloadLeadLength];

    /// <summary>Gets the bytes a packet's header takes.</summary>
    /// <param name="layout">How the packet is laid out.</param>
    /// <returns>The bytes before the payloads.</returns>
    private static int PacketHeaderLength(in AsfTestPacketLayout layout) =>
        MinimumHeaderLength + (layout.ErrorCorrection ? ErrorCorrectionLength : 0) + (layout.WritePacketLength ? WordLength : 0) + (layout.WritePadding ? WordLength : 0);

    /// <summary>Writes a packet's payloads, with the payload count when the packet holds several.</summary>
    /// <param name="layout">How the packet is laid out.</param>
    /// <param name="payloads">The payloads, built with a length field.</param>
    /// <returns>The bytes.</returns>
    private static byte[] PayloadBytes(in AsfTestPacketLayout layout, byte[][] payloads)
    {
        var body = new AsfTestWriter();
        if (layout.Multiple)
        {
            _ = body.AppendByte(payloads.Length | (WordType << PayloadLengthTypeShift));
        }

        foreach (var payload in payloads)
        {
            // A packet of one payload has no payload length field, so it is taken out.
            _ = body.Bytes(layout.Multiple ? payload : [.. payload[..PayloadLengthAt(payload)], .. payload[(PayloadLengthAt(payload) + WordLength)..]]);
        }

        return body.ToArray();
    }

    /// <summary>Writes a packet's header.</summary>
    /// <param name="layout">How the packet is laid out.</param>
    /// <param name="padding">The bytes of padding at the end of the packet.</param>
    /// <returns>The writer, which holds the header.</returns>
    private static AsfTestWriter PacketHeader(in AsfTestPacketLayout layout, int padding)
    {
        var writer = new AsfTestWriter();
        if (layout.ErrorCorrection)
        {
            _ = writer.AppendByte(ErrorCorrectionFlags).AppendByte(0).AppendByte(0);
        }

        var flags = (layout.Multiple ? 1 : 0) | (layout.WritePadding ? WordType << PaddingTypeShift : 0) | (layout.WritePacketLength ? WordType << PacketLengthTypeShift : 0);
        _ = writer.AppendByte(flags).AppendByte(PropertyFlags);
        _ = layout.WritePacketLength ? writer.AppendWord(layout.Size) : writer;
        _ = layout.WritePadding ? writer.AppendWord(padding) : writer;
        return writer.AppendDoubleWord((uint)layout.SendTime).AppendWord(0);
    }
}
