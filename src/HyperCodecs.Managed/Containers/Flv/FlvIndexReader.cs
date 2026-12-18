// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Containers.Flv;

/// <summary>Walks the tags of an FLV file, Adobe's Video File Format Specification version 10.1, Annex E, to index its packets.</summary>
internal static class FlvIndexReader
{
    /// <summary>The bytes of the version 1 file header.</summary>
    internal const int FileHeaderSize = 9;

    /// <summary>The largest script tag read for metadata; larger ones are skipped rather than buffered.</summary>
    private const int MaximumScriptBytes = 1 << 20;

    /// <summary>The offset of the version byte.</summary>
    private const int VersionAt = 3;

    /// <summary>The offset of the header length.</summary>
    private const int DataOffsetAt = 5;

    /// <summary>The milliseconds in a second.</summary>
    private const double MillisecondsPerSecond = 1_000;

    /// <summary>Checks the three signature bytes.</summary>
    /// <param name="prefix">The start of the file.</param>
    /// <returns>Whether the file starts with "FLV".</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool HasSignature(ReadOnlySpan<byte> prefix) => prefix.StartsWith("FLV"u8);

    /// <summary>Reads the file header and every complete tag.</summary>
    /// <param name="window">The buffered file.</param>
    /// <param name="start">The offset of the file header.</param>
    /// <param name="cancellationToken">Cancels between tags.</param>
    /// <returns>The packets, tracks and duration.</returns>
    /// <exception cref="InvalidDataException">The header is not an FLV header, or no tag describes audio or video.</exception>
    internal static FlvIndex Read(FileWindow window, long start, CancellationToken cancellationToken)
    {
        var header = window.Get(start, FileHeaderSize);
        if (header.Length < FileHeaderSize || !HasSignature(header) || header[VersionAt] == 0)
        {
            throw new InvalidDataException("The file does not start with an FLV header.");
        }

        var dataOffset = BinaryPrimitives.ReadUInt32BigEndian(header[DataOffsetAt..]);
        if (dataOffset < FileHeaderSize)
        {
            throw new InvalidDataException("The FLV header length is too short.");
        }

        var builder = new FlvTrackBuilder();
        var packets = new ContainerPacketBuffer<FlvPacket>();
        try
        {
            for (var offset = start + dataOffset + FlvTagHeader.PreviousSizeBytes; TryReadTag(window, offset, out var tag); offset += FlvTagHeader.Size + tag.DataSize + FlvTagHeader.PreviousSizeBytes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!tag.IsFiltered)
                {
                    AddTag(window, offset + FlvTagHeader.Size, tag, ref builder, ref packets);
                }
            }

            var tracks = builder.Build();
            if (tracks.Length == 0)
            {
                throw new InvalidDataException("The FLV file holds no audio or video.");
            }

            SetDurations(packets.Used);
            return new(packets.Items, packets.Count, tracks, Duration(builder.Metadata, packets.Used));
        }
        catch
        {
            packets.Return();
            throw;
        }
    }

    /// <summary>Reads the header of a tag that ends inside the file.</summary>
    /// <param name="window">The buffered file.</param>
    /// <param name="offset">The start of the tag.</param>
    /// <param name="tag">Receives the header.</param>
    /// <returns>Whether a complete tag starts at the offset; a cut-off last tag ends the file.</returns>
    private static bool TryReadTag(FileWindow window, long offset, out FlvTagHeader tag)
    {
        tag = default;
        var data = window.Get(offset, FlvTagHeader.Size);
        if (data.Length < FlvTagHeader.Size)
        {
            return false;
        }

        tag = FlvTagHeader.Read(data);
        return offset + FlvTagHeader.Size + tag.DataSize <= window.Length;
    }

    /// <summary>Indexes one tag by its type; reserved types are skipped.</summary>
    /// <param name="window">The buffered file.</param>
    /// <param name="dataStart">The offset of the tag data.</param>
    /// <param name="tag">The tag header.</param>
    /// <param name="builder">The stream descriptions.</param>
    /// <param name="packets">The packet index.</param>
    private static void AddTag(FileWindow window, long dataStart, FlvTagHeader tag, ref FlvTrackBuilder builder, ref ContainerPacketBuffer<FlvPacket> packets)
    {
        switch (tag.Type)
        {
            case FlvTagHeader.VideoType:
            {
                AddVideo(window, dataStart, tag, ref builder, ref packets);
                break;
            }

            case FlvTagHeader.AudioType:
            {
                AddAudio(window, dataStart, tag, ref builder, ref packets);
                break;
            }

            case FlvTagHeader.ScriptType when builder.Metadata == FlvMetadata.Empty && tag.DataSize <= MaximumScriptBytes:
            {
                builder.Metadata = FlvMetadata.Read(Peek(window, dataStart, tag.DataSize, tag.DataSize)) ?? FlvMetadata.Empty;
                break;
            }
        }
    }

    /// <summary>Indexes a video tag.</summary>
    /// <param name="window">The buffered file.</param>
    /// <param name="dataStart">The offset of the tag data.</param>
    /// <param name="tag">The tag header.</param>
    /// <param name="builder">The stream descriptions.</param>
    /// <param name="packets">The packet index.</param>
    private static void AddVideo(FileWindow window, long dataStart, FlvTagHeader tag, ref FlvTrackBuilder builder, ref ContainerPacketBuffer<FlvPacket> packets)
    {
        var data = Peek(window, dataStart, tag.DataSize, FlvVideoHeader.MaximumLength + FlvTrackBuilder.PictureProbeBytes);
        if (FlvVideoHeader.Read(data) is not { } header)
        {
            return;
        }

        if (header.CodecIdentifier == FlvVideoHeader.AvcCodec && header.PacketType == FlvVideoHeader.ConfigurationPacket)
        {
            data = Peek(window, dataStart, tag.DataSize, tag.DataSize);
        }

        builder.AddVideo(header, data);
        if (header.HoldsPicture && tag.DataSize > header.HeaderLength)
        {
            packets.Add(new(dataStart + header.HeaderLength, tag.DataSize - header.HeaderLength, true, tag.Time, header.CompositionOffset, header.IsKey));
        }
    }

    /// <summary>Indexes an audio tag.</summary>
    /// <param name="window">The buffered file.</param>
    /// <param name="dataStart">The offset of the tag data.</param>
    /// <param name="tag">The tag header.</param>
    /// <param name="builder">The stream descriptions.</param>
    /// <param name="packets">The packet index.</param>
    private static void AddAudio(FileWindow window, long dataStart, FlvTagHeader tag, ref FlvTrackBuilder builder, ref ContainerPacketBuffer<FlvPacket> packets)
    {
        var data = Peek(window, dataStart, tag.DataSize, FlvAudioHeader.AacHeaderLength);
        if (FlvAudioHeader.Read(data) is not { } header)
        {
            return;
        }

        if (!header.HoldsSound)
        {
            data = Peek(window, dataStart, tag.DataSize, tag.DataSize);
        }

        builder.AddAudio(header, data);
        if (header.HoldsSound && tag.DataSize > header.HeaderLength)
        {
            packets.Add(new(dataStart + header.HeaderLength, tag.DataSize - header.HeaderLength, false, tag.Time, 0, true));
        }
    }

    /// <summary>Gets the first bytes of a tag's data.</summary>
    /// <param name="window">The buffered file.</param>
    /// <param name="offset">The offset of the tag data.</param>
    /// <param name="dataSize">The bytes of tag data.</param>
    /// <param name="wanted">The bytes wanted.</param>
    /// <returns>Up to <paramref name="wanted"/> bytes, never past the end of the tag.</returns>
    private static ReadOnlySpan<byte> Peek(FileWindow window, long offset, int dataSize, int wanted)
    {
        var count = Math.Min(dataSize, wanted);
        var data = window.Get(offset, count);
        return data[..Math.Min(data.Length, count)];
    }

    /// <summary>Gives each packet the time until the next packet of its stream, and the last packet the gap before it.</summary>
    /// <param name="packets">The packet index.</param>
    private static void SetDurations(Span<FlvPacket> packets)
    {
        var lastVideo = -1;
        var lastAudio = -1;
        for (var index = 0; index < packets.Length; index++)
        {
            if (packets[index].IsVideo)
            {
                lastVideo = LinkDuration(packets, lastVideo, index);
            }
            else
            {
                lastAudio = LinkDuration(packets, lastAudio, index);
            }
        }
    }

    /// <summary>Gives the previous packet of a stream the time until this one, and this packet the same gap.</summary>
    /// <param name="packets">The packet index.</param>
    /// <param name="last">The previous packet of the same stream, or -1 when this is its first.</param>
    /// <param name="index">The packet being placed.</param>
    /// <returns>The index of this packet, which becomes the stream's previous packet.</returns>
    private static int LinkDuration(Span<FlvPacket> packets, int last, int index)
    {
        if (last >= 0)
        {
            packets[last] = packets[last] with { Duration = Math.Max(0, packets[index].DecodeTime - packets[last].DecodeTime) };
            packets[index] = packets[index] with { Duration = packets[last].Duration };
        }

        return index;
    }

    /// <summary>Finds how long the file plays.</summary>
    /// <param name="metadata">The onMetaData properties.</param>
    /// <param name="packets">The packet index.</param>
    /// <returns>The metadata duration when it gives one, otherwise the end of the latest packet.</returns>
    private static double Duration(FlvMetadata metadata, ReadOnlySpan<FlvPacket> packets)
    {
        if (metadata.Duration > 0)
        {
            return metadata.Duration;
        }

        var end = 0L;
        foreach (var packet in packets)
        {
            end = Math.Max(end, packet.PresentationTime + packet.Duration);
        }

        return end / MillisecondsPerSecond;
    }
}
