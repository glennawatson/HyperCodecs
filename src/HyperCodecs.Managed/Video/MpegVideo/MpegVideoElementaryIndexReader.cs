// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Containers;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Builds an MPEG video packet index from start codes, without reading or reconstructing transform data.</summary>
internal sealed class MpegVideoElementaryIndexReader
{
    /// <summary>The maximum number of packet entries held by one media index.</summary>
    internal const int MaximumPackets = 20_000_000;

    /// <summary>The physical packet offsets, in decode order.</summary>
    private readonly List<MpegVideoFilePacket> _packets = [];

    /// <summary>The time being assigned to the current group.</summary>
    private readonly MpegVideoFileTimeline _timeline = new();

    /// <summary>The original track associated with this stream.</summary>
    private MediaTrack? _track;

    /// <summary>The most recent sequence geometry and presentation rate.</summary>
    private MpegVideoSequence _sequence;

    /// <summary>The picture whose slices currently follow the last processed header.</summary>
    private MpegVideoFilePicture? _pending;

    /// <summary>The first sequence or group header of the next picture.</summary>
    private long? _nextLeadingHeader;

    /// <summary>Whether the leading headers include fresh decoder configuration.</summary>
    private bool _hasSequenceHeader;

    /// <summary>Whether the current field picture already has its second field.</summary>
    private bool _hasFieldPair;

    /// <summary>Indexes a complete MPEG elementary video stream.</summary>
    /// <param name="window">The input file window.</param>
    /// <param name="offset">The first sequence header.</param>
    /// <param name="cancellationToken">Cancels between start codes and while ordering the timeline.</param>
    /// <returns>The initialized track and packet index.</returns>
    /// <exception cref="InvalidDataException">The video stream does not have consistent headers and picture boundaries.</exception>
    internal static MpegVideoElementaryIndex Read(FileWindow window, long offset, CancellationToken cancellationToken)
    {
        var reader = new MpegVideoElementaryIndexReader();
        while (MpegVideoFileMarkers.TryFind(window, offset, out var marker, cancellationToken))
        {
            reader.Visit(window, marker, cancellationToken);
            offset = marker.Offset + MpegVideoFileMarkers.MarkerSize;
        }

        return reader.Finish(window.Length, cancellationToken);
    }

    /// <summary>Checks that the bytes of a picture can become one more packet.</summary>
    /// <param name="length">The bytes from the start of the picture to the start of the next.</param>
    /// <param name="packets">The packets already indexed.</param>
    /// <param name="missingField">Whether the picture is a field whose other field has not come.</param>
    /// <returns>Whether the picture can be a packet.</returns>
    internal static bool IsCompletePacket(long length, int packets, bool missingField) =>
        length is > 0 and <= int.MaxValue && packets < MaximumPackets && !missingField;

    /// <summary>Reads the current dimensions and rate from a sequence header and optional extension.</summary>
    /// <param name="window">The buffered stream.</param>
    /// <param name="marker">The sequence start code.</param>
    /// <param name="cancellationToken">Cancels before fetching the optional extension.</param>
    /// <returns>The playback layout from the complete sequence header.</returns>
    private static MpegVideoSequence ReadSequence(FileWindow window, MpegVideoFileMarker marker, CancellationToken cancellationToken)
    {
        Span<byte> weights = stackalloc byte[MpegVideoQuantization.MatrixBytes];
        var sequence = MpegVideoHeaders.ReadSequence(MpegVideoFileMarkers.ReadHeader(window, marker), weights);
        if (!MpegVideoFileMarkers.TryFind(window, marker.Offset + MpegVideoFileMarkers.MarkerSize, out var next, cancellationToken)
            || next.Identifier != MpegVideoStartCodes.Extension)
        {
            return sequence;
        }

        var bits = new MostSignificantBitReader(MpegVideoFileMarkers.ReadHeader(window, next));
        return bits.Read(MpegVideoHeaders.ExtensionBits) == MpegVideoHeaders.SequenceExtension ? MpegVideoHeaders.ReadSequenceExtension(ref bits, sequence) : sequence;
    }

    /// <summary>Reads the coding extension of an MPEG-2 picture for field pairing and timing.</summary>
    /// <param name="window">The buffered stream.</param>
    /// <param name="marker">The picture start code.</param>
    /// <param name="header">The picture header before the MPEG-2 extension.</param>
    /// <param name="cancellationToken">Cancels before fetching the following header.</param>
    /// <returns>The frame or field layout and its presentation flags.</returns>
    /// <exception cref="InvalidDataException">The picture has no coding extension.</exception>
    private static MpegVideoPictureCoding ReadPictureCoding(FileWindow window, MpegVideoFileMarker marker, ref MpegVideoPictureHeader header, CancellationToken cancellationToken)
    {
        if (MpegVideoFileMarkers.TryFind(window, marker.Offset + MpegVideoFileMarkers.MarkerSize, out var next, cancellationToken)
            && next.Identifier == MpegVideoStartCodes.Extension)
        {
            var bits = new MostSignificantBitReader(MpegVideoFileMarkers.ReadHeader(window, next));
            if (bits.Read(MpegVideoHeaders.ExtensionBits) == MpegVideoHeaders.PictureExtension)
            {
                return MpegVideoHeaders.ReadPictureExtension(ref bits, ref header);
            }
        }

        throw new InvalidDataException("An MPEG-2 elementary picture has no picture coding extension.");
    }

    /// <summary>Validates that two picture headers can share one output frame.</summary>
    /// <param name="first">The first field's headers.</param>
    /// <param name="next">The candidate second field.</param>
    /// <returns>Whether the candidate is the opposite field of the same frame.</returns>
    private static bool IsSecondField(in MpegVideoFilePicture first, in MpegVideoFilePicture next) =>
        next.Coding.IsField && first.Coding.Structure != next.Coding.Structure && first.Header.TemporalReference == next.Header.TemporalReference;

    /// <summary>Processes the next relevant stream header.</summary>
    /// <param name="window">The buffered stream.</param>
    /// <param name="marker">The start code to visit.</param>
    /// <param name="cancellationToken">Cancels during header parsing or timeline updates.</param>
    private void Visit(FileWindow window, MpegVideoFileMarker marker, CancellationToken cancellationToken)
    {
        switch (marker.Identifier)
        {
            case MpegVideoStartCodes.Sequence:
            {
                ObserveSequence(ReadSequence(window, marker, cancellationToken));
                _nextLeadingHeader ??= marker.Offset;
                _hasSequenceHeader = true;
                break;
            }

            case MpegVideoStartCodes.Group:
            {
                _nextLeadingHeader ??= marker.Offset;
                break;
            }

            case MpegVideoStartCodes.Picture:
            {
                var reader = new MostSignificantBitReader(MpegVideoFileMarkers.ReadHeader(window, marker));
                var header = MpegVideoHeaders.ReadPictureIdentity(ref reader, _sequence.Mpeg2);
                var coding = _sequence.Mpeg2 ? ReadPictureCoding(window, marker, ref header, cancellationToken) : MpegVideoPictureCoding.Frame;
                StartPicture(new(_nextLeadingHeader ?? marker.Offset, marker.Offset, header, coding, _sequence, _hasSequenceHeader), cancellationToken);
                break;
            }
        }
    }

    /// <summary>Initializes the track or validates a repeated sequence header.</summary>
    /// <param name="sequence">The latest coded size and video standard.</param>
    /// <exception cref="InvalidDataException">The header changes the track's codec or coded dimensions.</exception>
    private void ObserveSequence(MpegVideoSequence sequence)
    {
        var codec = sequence.Mpeg2 ? MediaCodec.Mpeg2Video : MediaCodec.Mpeg1Video;
        _track ??= new(0, MediaTrackKind.Video, codec, 0, 0, 0, sequence.Width, sequence.Height, default);

        if (_track.Codec != codec || _track.Width != sequence.Width || _track.Height != sequence.Height)
        {
            throw new InvalidDataException("An MPEG elementary stream changes the coded track layout.");
        }

        _sequence = sequence;
    }

    /// <summary>Starts a fresh packet, or joins the second field to the previous picture.</summary>
    /// <param name="picture">The coded picture just encountered.</param>
    /// <param name="cancellationToken">Cancels while assigning presentation times.</param>
    /// <exception cref="InvalidDataException">A field lacks its matching partner.</exception>
    private void StartPicture(in MpegVideoFilePicture picture, CancellationToken cancellationToken)
    {
        if (_pending is { } first && first.Coding.IsField && !_hasFieldPair)
        {
            if (_nextLeadingHeader.HasValue || !IsSecondField(first, picture))
            {
                throw new InvalidDataException("An MPEG-2 elementary picture is missing its corresponding field.");
            }

            _hasFieldPair = true;
            return;
        }

        AppendPacket(picture.Offset);
        if (_nextLeadingHeader.HasValue)
        {
            _timeline.AssignTimes(_packets, cancellationToken);
        }

        _pending = picture;
        _nextLeadingHeader = null;
        _hasSequenceHeader = false;
        _hasFieldPair = false;
    }

    /// <summary>Records the packet from the previous picture start through its final slice.</summary>
    /// <param name="end">The exclusive end of the coded picture's bytes.</param>
    /// <exception cref="InvalidDataException">A packet is incomplete or larger than the media packet representation.</exception>
    private void AppendPacket(long end)
    {
        if (_pending is not { } picture)
        {
            return;
        }

        var length = end - picture.Offset;
        if (!IsCompletePacket(length, _packets.Count, picture.Coding.IsField && !_hasFieldPair))
        {
            throw new InvalidDataException("An MPEG elementary picture has incomplete or excessive coded data.");
        }

        _timeline.Record(picture.Header.TemporalReference, _packets.Count);
        _packets.Add(new(picture.Offset, picture.PictureOffset, (int)length, 0, picture.Duration, picture.IsKey, picture.HasSequenceHeader));
    }

    /// <summary>Completes the last packet and presentation group.</summary>
    /// <param name="length">The end of input.</param>
    /// <param name="cancellationToken">Cancels timeline processing.</param>
    /// <returns>The track and finished index.</returns>
    /// <exception cref="InvalidDataException">The stream has no complete sequence and picture.</exception>
    private MpegVideoElementaryIndex Finish(long length, CancellationToken cancellationToken)
    {
        AppendPacket(length);
        _timeline.AssignTimes(_packets, cancellationToken);
        if (_track is null || _packets.Count == 0 || !_packets[0].IsKey)
        {
            throw new InvalidDataException("The MPEG elementary stream has no sequence starting at a random-access picture.");
        }

        return new(_track, _packets, _timeline.EndTime);
    }
}
