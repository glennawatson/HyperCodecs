// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegProgram;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Gathers the payload of one elementary stream from the transport packets that carry it.</summary>
/// <param name="stream">The stream as the program map table lists it.</param>
internal sealed class MpegTsStreamData(MpegTsElementaryStream stream)
{
    /// <summary>The presentation time of the open packetized elementary stream packet, until its first bytes are added.</summary>
    private long? _pendingTimestamp;

    /// <summary>Gets the stream as the program map table lists it.</summary>
    internal MpegTsElementaryStream Stream { get; private set; } = stream;

    /// <summary>Gets the stream's bytes in each transport packet, in order; the elementary stream is these joined.</summary>
    internal ContainerPooledList<MpegProgramVideoSegment> Segments { get; } = new();

    /// <summary>Gets where each packetized elementary stream packet's payload starts.</summary>
    internal ContainerPooledList<MpegTsUnit> Units { get; } = new();

    /// <summary>Gets the length of the elementary stream gathered so far.</summary>
    internal long Length { get; private set; }

    /// <summary>Gets a value indicating whether a packetized elementary stream packet with a readable header is open, so continuing payloads belong to it.</summary>
    internal bool IsOpen { get; private set; }

    /// <summary>Starts a packetized elementary stream packet.</summary>
    /// <param name="fileOffset">The file offset of the first payload byte after the packetized elementary stream header.</param>
    /// <param name="length">The payload bytes after the header in this transport packet.</param>
    /// <param name="presentationTimestamp">The packet's presentation time, when it has one.</param>
    /// <param name="randomAccess">Whether the transport packet marks a point where decoding can start.</param>
    internal void Start(long fileOffset, int length, long? presentationTimestamp, bool randomAccess)
    {
        IsOpen = true;
        Units.Add(new(Length, presentationTimestamp, randomAccess));
        _pendingTimestamp = presentationTimestamp;
        Continue(fileOffset, length);
    }

    /// <summary>Adds the payload of a transport packet that continues the open packetized elementary stream packet.</summary>
    /// <param name="fileOffset">The file offset of the payload.</param>
    /// <param name="length">The payload's length.</param>
    internal void Continue(long fileOffset, int length)
    {
        if (length == 0)
        {
            return;
        }

        // The timestamp goes with the packetized elementary stream packet's first bytes, which may come in a later transport packet when the header fills the first.
        Segments.Add(new(fileOffset, Length, length, _pendingTimestamp));
        _pendingTimestamp = null;
        Length += length;
    }

    /// <summary>Sets the stream type once the stream has been seen; a program stream names it in a map that can come after the stream's first packets, or leaves it to the stream's bytes.</summary>
    /// <param name="streamType">The stream type.</param>
    internal void SetStreamType(int streamType) => Stream = Stream with { StreamType = streamType };

    /// <summary>Drops payloads until the next packetized elementary stream packet with a readable header.</summary>
    internal void Close() => IsOpen = false;

    /// <summary>Gives both lists back to their pool; a track that keeps the stream's pieces gives back only the packetized elementary stream packet starts.</summary>
    /// <param name="keepSegments">Whether the pieces are still needed.</param>
    internal void Return(bool keepSegments)
    {
        Units.Return();
        if (!keepSegments)
        {
            Segments.Return();
        }
    }
}
