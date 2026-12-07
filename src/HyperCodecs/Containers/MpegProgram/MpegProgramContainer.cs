// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>Opens the first MPEG-1 or MPEG-2 video track in a seekable program stream.</summary>
internal static class MpegProgramContainer
{
    /// <summary>Checks for an MPEG pack header and indexes its video packets.</summary>
    /// <param name="stream">The program stream, positioned at its first pack.</param>
    /// <returns>The open video track or null. The successful container owns the original stream.</returns>
    internal static MpegVideoElementaryContainer? TryOpen(Stream stream)
    {
        if (!stream.CanSeek)
        {
            return null;
        }

        var beginning = stream.Position;
        var file = new FileWindow(stream);
        try
        {
            var data = file.Get(beginning, sizeof(uint));
            if (data.Length >= sizeof(uint) && BinaryPrimitives.ReadUInt32BigEndian(data) == MpegProgramPackHeader.StartCode)
            {
                var streams = MpegProgramVideoIndexReader.Read(file, beginning, CancellationToken.None);
                return TryOpenVideo(stream, streams, CancellationToken.None);
            }
        }
        catch (InvalidDataException)
        {
            // A failed probe leaves the original stream usable by other readers.
        }
        finally
        {
            file.Release();
            stream.Position = beginning;
        }

        return null;
    }

    /// <summary>Builds the elementary picture index over the first supported video track.</summary>
    /// <param name="source">The program stream supplying the original video bytes.</param>
    /// <param name="streams">The payload index for each video stream identifier.</param>
    /// <param name="cancellationToken">Cancels picture parsing.</param>
    /// <returns>The open MPEG video track, if one was found.</returns>
    private static MpegVideoElementaryContainer? TryOpenVideo(
        Stream source,
        Dictionary<uint, List<MpegProgramVideoSegment>> streams,
        CancellationToken cancellationToken)
    {
        foreach (var segments in streams.Values)
        {
            var video = new MpegProgramVideoStream(source, segments);
            var window = new FileWindow(video);
            try
            {
                var sequenceOffset = MpegVideoElementaryContainer.FindSequenceHeader(window, 0);
                if (sequenceOffset >= 0)
                {
                    var index = MpegVideoElementaryIndexReader.Read(window, sequenceOffset, cancellationToken);
                    var timedIndex = MpegProgramVideoClock.Apply(index, segments, cancellationToken);
                    var container = new MpegVideoElementaryContainer(video, timedIndex);
                    video.OwnsSource = true;
                    return container;
                }
            }
            catch (InvalidDataException)
            {
                // Other video stream identifiers can still hold supported tracks.
            }
            finally
            {
                window.Release();
            }

            video.Dispose();
        }

        return null;
    }
}
