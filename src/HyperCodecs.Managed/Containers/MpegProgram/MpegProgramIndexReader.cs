// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegTs;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>Reads a program stream into the packets of every track it can read, in file order.</summary>
internal static class MpegProgramIndexReader
{
    /// <summary>Reads the file.</summary>
    /// <param name="window">The file.</param>
    /// <param name="source">The file's stream, which the elementary streams are read from.</param>
    /// <param name="start">The offset of the first pack.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The packets and tracks; the caller owns the pooled packet array.</returns>
    /// <exception cref="InvalidDataException">The file holds no stream this library reads.</exception>
    internal static MpegTsFileIndex Read(FileWindow window, Stream source, long start, CancellationToken cancellationToken)
    {
        var streams = MpegProgramDemuxer.Read(window, start, cancellationToken);
        try
        {
            foreach (var data in streams)
            {
                Prepare(source, data, cancellationToken);
            }
        }
        catch
        {
            foreach (var data in streams)
            {
                data.Return(false);
            }

            throw;
        }

        return MpegTsIndexReader.Build(streams, source, MpegProgramStreamTypes.CodecOf, cancellationToken);
    }

    /// <summary>Names the coding of a video stream the program stream map did not list, and cuts an H.264 stream into access units.</summary>
    /// <param name="source">The file's stream.</param>
    /// <param name="data">The stream.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    private static void Prepare(Stream source, MpegTsStreamData data, CancellationToken cancellationToken)
    {
        // A stream the demuxer made has a payload, because it is made when a packet holds one.
        var type = data.Stream.StreamType;
        if (type is not (MpegProgramStreamTypes.Unspecified or MpegTsStreamTypes.H264))
        {
            return;
        }

        using var elementary = new MpegProgramVideoStream(source, data.Segments);
        var window = new FileWindow(elementary);
        try
        {
            if (type == MpegProgramStreamTypes.Unspecified)
            {
                // MPEG video starts with a sequence header; the only other video coding a stream without a map is read is H.264.
                type = MpegVideoElementaryContainer.FindSequenceHeader(window, 0) >= 0 ? MpegTsStreamTypes.Mpeg2Video : MpegTsStreamTypes.H264;
                data.SetStreamType(type);
            }

            if (type == MpegTsStreamTypes.H264)
            {
                MpegProgramAccessUnits.Split(data, window, cancellationToken);
            }
        }
        finally
        {
            window.Release();
        }
    }
}
