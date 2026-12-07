// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Decodes MPEG-1 and MPEG-2 frame pictures.</summary>
internal sealed class MpegVideoDecoder : VideoDecoder
{
    /// <summary>The largest width or height representable with sequence extensions.</summary>
    private const int MaximumExtent = 0x3FFF;

    /// <summary>The limit for a dimension of an MPEG-1 sequence.</summary>
    private const int MaximumMpeg1Extent = 0xFFF;

    /// <summary>The track whose packets are decoded.</summary>
    private readonly MediaTrack _track;

    /// <summary>The quantization matrices from the codec configuration.</summary>
    private readonly byte[] _initialMatrices = new byte[MpegVideoQuantization.MatrixBytes];

    /// <summary>The sequence settings from the codec configuration.</summary>
    private readonly MpegVideoSequence _initialSequence;

    /// <summary>The latest usable quantization matrices.</summary>
    private readonly byte[] _matrices = new byte[MpegVideoQuantization.MatrixBytes];

    /// <summary>The reusable coded surfaces and prediction references.</summary>
    private readonly MpegVideoCodedFrames _coded = new();

    /// <summary>The latest usable sequence extension and geometry.</summary>
    private MpegVideoSequence _sequence;

    /// <summary>The display rectangle of the last anchor, pending any earlier B-pictures.</summary>
    private VideoFrame? _pending;

    /// <summary>The first field of a separately coded frame.</summary>
    private MpegVideoPendingField? _field;

    /// <summary>Initializes a new instance of the <see cref="MpegVideoDecoder"/> class.</summary>
    /// <param name="track">The track with the optional sequence headers.</param>
    private MpegVideoDecoder(MediaTrack track)
        : base(track.Width, track.Height)
    {
        _track = track;
        _initialSequence = ReadConfiguration(track, _initialMatrices);
        Reset();
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output) => Decode(packet, output, CancellationToken.None);

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_field.HasValue)
        {
            throw new InvalidDataException("The MPEG stream ends after the first field of a frame.");
        }

        ReleaseAnchor(output);
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        _sequence = _initialSequence;
        _initialMatrices.CopyTo(_matrices.AsSpan());
        _coded.Reset();
        if (_field is { } field)
        {
            _coded.Return(field.Coded);
            _field = null;
        }

        if (_pending is not { } pending)
        {
            return;
        }

        Recycle(pending);
        _pending = null;
    }

    /// <summary>Creates the MPEG video decoder for a supported track.</summary>
    /// <param name="track">The MPEG video track.</param>
    /// <returns>The decoder or null for an invalid layout.</returns>
    internal static MpegVideoDecoder? Create(MediaTrack track) => HasValidDimensions(track) ? new(track) : null;

    /// <summary>Returns the maximum reorder delay of a readable track.</summary>
    /// <param name="track">The track with the optional sequence headers.</param>
    /// <returns>Zero for a low-delay sequence, one for a sequence that permits B-pictures, or negative one for an unsupported track.</returns>
    internal static int ReorderDepth(MediaTrack track)
    {
        if (!HasValidDimensions(track))
        {
            return -1;
        }

        Span<byte> matrices = stackalloc byte[MpegVideoQuantization.MatrixBytes];
        try
        {
            return ReadConfiguration(track, matrices).LowDelay ? 0 : 1;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return -1;
        }
    }

    /// <summary>Decodes one frame and appends any complete pictures ready for display.</summary>
    /// <param name="packet">The coded picture with optional sequence information.</param>
    /// <param name="output">Receives complete pictures in presentation order.</param>
    /// <param name="cancellationToken">Cancels between start codes and macroblocks.</param>
    /// <exception cref="InvalidDataException">The packet is missing its picture or has invalid slice data.</exception>
    internal void Decode(MediaPacket packet, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();
        Span<byte> matrices = stackalloc byte[MpegVideoQuantization.MatrixBytes];
        _matrices.CopyTo(matrices);
        var units = new MpegVideoStartCodes(packet.Data);
        var headers = new MpegVideoPacketHeaders(_sequence);
        while (units.MoveNext(cancellationToken))
        {
            if (IsSlice(units.Marker))
            {
                var plan = headers.GetSlicePlan(_track);
                DecodePicture(ref units, output, packet.Time, plan, matrices, cancellationToken);
                matrices.CopyTo(_matrices);
                _sequence = plan.Sequence;
                return;
            }

            headers.Read(units.Marker, units.Payload, matrices, cancellationToken);
        }

        throw new InvalidDataException("The MPEG video packet has no picture slices.");
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // The sequence contains only managed buffers.
    }

    /// <summary>Checks that the track size can occur in a sequence header.</summary>
    /// <param name="track">The track dimensions.</param>
    /// <returns>Whether the extent fits the codec's size fields.</returns>
    private static bool HasValidDimensions(MediaTrack track)
    {
        var limit = track.Codec == MediaCodec.Mpeg2Video ? MaximumExtent : MaximumMpeg1Extent;
        return track.Width > 0 && track.Width <= limit && track.Height > 0 && track.Height <= limit;
    }

    /// <summary>Determines whether a start code introduces slice data.</summary>
    /// <param name="marker">The value after the start prefix.</param>
    /// <returns>Whether the marker contains a slice position.</returns>
    private static bool IsSlice(byte marker) => marker is >= MpegVideoStartCodes.FirstSlice and <= MpegVideoStartCodes.LastSlice;

    /// <summary>Reads the initial sequence headers stored outside the picture packets.</summary>
    /// <param name="track">The track with the optional sequence headers.</param>
    /// <param name="matrices">Receives the configured quantization matrices.</param>
    /// <returns>The configured sequence, if present.</returns>
    private static MpegVideoSequence ReadConfiguration(MediaTrack track, Span<byte> matrices)
    {
        if (track.Configuration.IsEmpty)
        {
            return default;
        }

        var units = new MpegVideoStartCodes(track.Configuration.Span);
        var headers = new MpegVideoPacketHeaders(default);
        while (units.MoveNext(CancellationToken.None) && !IsSlice(units.Marker))
        {
            headers.Read(units.Marker, units.Payload, matrices, CancellationToken.None);
        }

        headers.ValidateSequence(track);
        return headers.Sequence;
    }

    /// <summary>Reads contiguous slices and verifies complete coverage of the coded picture or field.</summary>
    /// <param name="units">The start-code reader on the first slice.</param>
    /// <param name="coded">The picture's padded destination.</param>
    /// <param name="plan">The picture headers and available prediction references.</param>
    /// <param name="matrices">The active quantization matrices.</param>
    /// <param name="cancellationToken">Cancels between slices and macroblocks.</param>
    /// <returns>Whether the start-code reader now holds a following picture header.</returns>
    /// <exception cref="InvalidDataException">The slices do not cover a complete coded picture.</exception>
    private static bool ReadSlices(
        scoped ref MpegVideoStartCodes units,
        VideoFrame coded,
        in MpegVideoSlicePlan plan,
        scoped ReadOnlySpan<byte> matrices,
        CancellationToken cancellationToken)
    {
        var covered = 0;
        do
        {
            MpegVideoSlice.Read(units.Marker, units.Payload, coded, plan, matrices, ref covered, cancellationToken);
        }
        while (units.MoveNext(cancellationToken) && IsSlice(units.Marker));

        if (covered != plan.Sequence.Columns * plan.Rows)
        {
            throw new InvalidDataException("An MPEG video picture lacks one or more macroblocks.");
        }

        return units.Marker == MpegVideoStartCodes.Picture;
    }

    /// <summary>Verifies that consecutive coded fields belong to the same frame.</summary>
    /// <param name="first">The completed first field.</param>
    /// <param name="second">The headers of the candidate second field.</param>
    /// <exception cref="InvalidDataException">The types, position, or temporal reference differ.</exception>
    private static void ValidateFieldPair(in MpegVideoPendingField first, in MpegVideoSlicePlan second)
    {
        var a = first.Plan;
        if (!second.Picture.IsField || a.Picture.Structure == second.Picture.Structure || a.Sequence != second.Sequence
            || a.Header.TemporalReference != second.Header.TemporalReference || (a.Header.Type == MpegVideoPictureType.Bidirectional) != (second.Header.Type == MpegVideoPictureType.Bidirectional))
        {
            throw new InvalidDataException("An MPEG-2 field is not paired with the opposite field of the same frame.");
        }
    }

    /// <summary>Reconstructs and publishes a frame only once it is complete.</summary>
    /// <param name="units">The start-code reader on the first slice.</param>
    /// <param name="output">Receives the picture after successful decoding.</param>
    /// <param name="time">The presentation timestamp.</param>
    /// <param name="plan">The sequence and picture configuration.</param>
    /// <param name="matrices">The current quantization matrices.</param>
    /// <param name="cancellationToken">Cancels between slices and macroblocks.</param>
    /// <exception cref="InvalidDataException">The slices do not form exactly one complete picture.</exception>
    private void DecodePicture(
        scoped ref MpegVideoStartCodes units,
        List<VideoFrame> output,
        double time,
        in MpegVideoSlicePlan plan,
        scoped Span<byte> matrices,
        CancellationToken cancellationToken)
    {
        var pending = _field;
        if (pending is { } first)
        {
            ValidateFieldPair(first, plan);
        }

        var coded = pending?.Coded ?? _coded.Rent(plan.Sequence);
        var complete = false;
        try
        {
            if (ReadCodedPicture(ref units, coded, plan, pending, matrices, cancellationToken))
            {
                PublishFrame(coded, pending?.Time ?? time, output, plan, cancellationToken);
                _field = null;
            }
            else
            {
                _field = new(coded, plan, time);
            }

            complete = true;
        }
        finally
        {
            if (!complete && !pending.HasValue)
            {
                _coded.Return(coded);
            }
        }
    }

    /// <summary>Reconstructs one frame, or its fields, while holding back the surface until both fields are present.</summary>
    /// <param name="units">The start-code reader on the first slice.</param>
    /// <param name="coded">The surface being reconstructed.</param>
    /// <param name="plan">The current picture headers.</param>
    /// <param name="pending">A previous packet's decoded first field.</param>
    /// <param name="matrices">The active quantization matrices, which another picture header can change.</param>
    /// <param name="cancellationToken">Cancels when reading slices or a second field.</param>
    /// <returns>Whether every field of the frame has been reconstructed.</returns>
    /// <exception cref="InvalidDataException">A second coded picture in the packet is not the matching field.</exception>
    private bool ReadCodedPicture(
        scoped ref MpegVideoStartCodes units,
        VideoFrame coded,
        in MpegVideoSlicePlan plan,
        MpegVideoPendingField? pending,
        scoped Span<byte> matrices,
        CancellationToken cancellationToken)
    {
        var references = _coded.GetReferences(plan.Header.Type);
        var otherField = plan.Header.Type == MpegVideoPictureType.Predictive ? pending?.Coded : null;
        var slicePlan = plan with { References = references with { OtherField = otherField } };
        if (!ReadSlices(ref units, coded, slicePlan, matrices, cancellationToken))
        {
            return !plan.Picture.IsField || pending.HasValue;
        }

        if (!plan.Picture.IsField || pending.HasValue)
        {
            throw new InvalidDataException("The MPEG video packet contains another frame.");
        }

        var second = ReadSecondField(ref units, plan.Sequence, matrices, cancellationToken);
        ValidateFieldPair(new(coded, plan, 0), second);
        references = _coded.GetReferences(second.Header.Type);
        otherField = second.Header.Type == MpegVideoPictureType.Predictive ? coded : null;
        second = second with { References = references with { OtherField = otherField } };
        if (ReadSlices(ref units, coded, second, matrices, cancellationToken))
        {
            throw new InvalidDataException("The MPEG video packet contains more than one frame's fields.");
        }

        return true;
    }

    /// <summary>Reads the headers preceding the second field of a combined packet.</summary>
    /// <param name="units">The start-code reader on the second picture header.</param>
    /// <param name="sequence">The current sequence, already validated for the first field.</param>
    /// <param name="matrices">The writable quantization tables.</param>
    /// <param name="cancellationToken">Cancels between headers.</param>
    /// <returns>The current picture headers, with the reader on the first slice.</returns>
    /// <exception cref="InvalidDataException">The packet ends before the second field's slices.</exception>
    private MpegVideoSlicePlan ReadSecondField(scoped ref MpegVideoStartCodes units, MpegVideoSequence sequence, scoped Span<byte> matrices, CancellationToken cancellationToken)
    {
        var headers = new MpegVideoPacketHeaders(sequence);
        do
        {
            if (IsSlice(units.Marker))
            {
                return headers.GetSlicePlan(_track);
            }

            headers.Read(units.Marker, units.Payload, matrices, cancellationToken);
        }
        while (units.MoveNext(cancellationToken));

        throw new InvalidDataException("The second MPEG-2 field has no slices.");
    }

    /// <summary>Copies the presentation rectangle and retains the coded anchor for prediction.</summary>
    /// <param name="coded">The surface after successful reconstruction.</param>
    /// <param name="time">The presentation timestamp of the frame.</param>
    /// <param name="output">The caller's presentation queue.</param>
    /// <param name="plan">The picture type and layout.</param>
    /// <param name="cancellationToken">Cancels before publishing the picture.</param>
    private void PublishFrame(VideoFrame coded, double time, List<VideoFrame> output, in MpegVideoSlicePlan plan, CancellationToken cancellationToken)
    {
        var frame = RentFrame(Width, Height, time, plan.Sequence.HorizontalShift, plan.Sequence.VerticalShift, VideoFrame.ByteSampleBits);
        var complete = false;
        try
        {
            MpegVideoCodedFrames.CopyVisible(coded, frame, cancellationToken);
            Present(frame, output, plan);
            _coded.Commit(coded, plan.Header.Type);
            complete = true;
        }
        finally
        {
            if (!complete)
            {
                Recycle(frame);
            }
        }
    }

    /// <summary>Publishes a reconstructed picture in display order, delaying anchors when necessary.</summary>
    /// <param name="frame">The decoded display rectangle.</param>
    /// <param name="output">The caller's presentation queue.</param>
    /// <param name="plan">The prediction and delay of the current picture.</param>
    private void Present(VideoFrame frame, List<VideoFrame> output, in MpegVideoSlicePlan plan)
    {
        if (plan.Header.Type is MpegVideoPictureType.Bidirectional or MpegVideoPictureType.ConstantCoefficientsOnly)
        {
            output.Add(frame);
            return;
        }

        ReleaseAnchor(output);
        if (plan.Sequence.LowDelay)
        {
            output.Add(frame);
            return;
        }

        _pending = frame;
    }

    /// <summary>Publishes the held anchor, if any.</summary>
    /// <param name="output">The caller's presentation queue.</param>
    private void ReleaseAnchor(List<VideoFrame> output)
    {
        if (_pending is not { } pending)
        {
            return;
        }

        output.Add(pending);
        _pending = null;
    }
}
