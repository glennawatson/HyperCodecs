// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Aac;
using HyperCodecs.Containers;
using HyperCodecs.Containers.Asf;
using HyperCodecs.Containers.Avi;
using HyperCodecs.Containers.Flv;
using HyperCodecs.Containers.MpegProgram;
using HyperCodecs.Containers.MpegTs;
using HyperCodecs.Flac;
using HyperCodecs.Matroska;
using HyperCodecs.Mp3;
using HyperCodecs.Mp4;
using HyperCodecs.Ogg;
using HyperCodecs.Video.H263;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs;

/// <summary>Opens media files by looking at what they hold, not at their names.</summary>
public static class MediaContainers
{
    /// <summary>Opens a file.</summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>The container, which owns the file, or <see langword="null"/> when no container this library reads fits it.</returns>
    public static MediaContainer? Open(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.RandomAccess);
        var opened = Open(stream);
        if (opened is null)
        {
            stream.Dispose();
        }

        return opened;
    }

    /// <summary>Opens a stream.</summary>
    /// <param name="stream">The file; it must be able to seek.</param>
    /// <returns>The container, which owns the stream, or <see langword="null"/> when no container this library reads fits it. The stream is left open then.</returns>
    public static MediaContainer? Open(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return TryOpenVideoStream(stream)
            ?? AviContainer.TryOpen(stream)
            ?? WaveContainer.TryOpen(stream)
            ?? FlacContainer.TryOpen(stream)
            ?? OggContainer.TryOpen(stream)
            ?? Mp4Container.TryOpen(stream)
            ?? MatroskaContainer.TryOpen(stream)
            ?? MpegVideoElementaryContainer.TryOpen(stream)
            ?? AdtsContainer.TryOpen(stream)
            ?? (MediaContainer?)Mp3Container.TryOpen(stream);
    }

    /// <summary>Recognizes Flash Video, ASF, MPEG, MPEG transport streams and H.263 video before probing unrelated container formats.</summary>
    /// <param name="stream">The original media input.</param>
    /// <returns>A video container, or null without changing the stream position.</returns>
    private static MediaContainer? TryOpenVideoStream(Stream stream)
    {
        if (!stream.CanSeek)
        {
            return null;
        }

        Span<byte> prefix = stackalloc byte[sizeof(uint)];
        var beginning = stream.Position;
        var length = stream.ReadAtLeast(prefix, prefix.Length, false);
        stream.Position = beginning;
        if (length != prefix.Length)
        {
            return null;
        }

        const uint VideoSequence = 0x00000100 | MpegVideoStartCodes.Sequence;
        const int LeadByteShift = 24;
        return FlvIndexReader.HasSignature(prefix) ? FlvContainer.TryOpen(stream) : BinaryPrimitives.ReadUInt32BigEndian(prefix) switch
        {
            VideoSequence => MpegVideoElementaryContainer.TryOpen(stream),
            MpegProgramPackHeader.StartCode => MpegProgramContainer.TryOpen(stream),
            AsfObjectHeader.HeaderSignature => AsfContainer.TryOpen(stream),
            var code when H263PictureHeader.HasStartPrefix(code) => H263ElementaryContainer.TryOpen(stream),
            var code when code >> LeadByteShift == MpegTsPacketHeader.SyncByte => MpegTsContainer.TryOpen(stream),
            _ => null,
        };
    }
}
