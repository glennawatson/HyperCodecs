// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Matroska;

/// <summary>Multiplexes already coded video frames into a single-track Matroska document.</summary>
public static class MatroskaVideoEncoder
{
    /// <summary>The nanoseconds in one TimeSpan tick.</summary>
    private const ulong NanosecondsPerTick = 100;

    /// <summary>Appends a complete Matroska file without seeking, indexing or copying frames to an intermediate buffer.</summary>
    /// <param name="track">The video dimensions, coding and optional constant frame timing.</param>
    /// <param name="frames">Nonempty packets in decode order with nondecreasing presentation times, starting at a key frame.</param>
    /// <param name="destination">The output for the file. Existing bytes are preserved.</param>
    /// <param name="cancellationToken">Cancels sizing or writing. Cancellation during writing may leave partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dimension, duration, timestamp, codec or length is outside the supported range.</exception>
    /// <exception cref="ArgumentException">A key frame or required codec private data is missing, or a codec without private data was supplied some.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    public static void Encode(MatroskaVideoTrack track, ReadOnlySpan<MatroskaVideoFrame> frames, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var codecIdentifier = GetCodecIdentifier(in track);
        ValidateTrack(in track);
        ValidateFrames(frames, track.Codec == MatroskaVideoCodec.MotionJpeg, cancellationToken);
        var layout = Measure(in track, frames, codecIdentifier.Length, cancellationToken);

        MatroskaVideoHeaders.Write(destination, in track, codecIdentifier, in layout, cancellationToken);
        MatroskaVideoClusters.Write(destination, frames, cancellationToken);
    }

    /// <summary>Resolves the documented Matroska codec mapping.</summary>
    /// <param name="track">The source track properties.</param>
    /// <returns>The ASCII wire identifier for the codec.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The codec has no writer mapping.</exception>
    private static ReadOnlySpan<byte> GetCodecIdentifier(in MatroskaVideoTrack track) => track.Codec switch
    {
        MatroskaVideoCodec.H264 => "V_MPEG4/ISO/AVC"u8,
        MatroskaVideoCodec.H265 => "V_MPEGH/ISO/HEVC"u8,
        MatroskaVideoCodec.MotionJpeg => "V_MJPEG"u8,
        MatroskaVideoCodec.Vp8 => "V_VP8"u8,
        MatroskaVideoCodec.Vp9 => "V_VP9"u8,
        MatroskaVideoCodec.Ffv1 => "V_FFV1"u8,
        MatroskaVideoCodec.Av1 => "V_AV1"u8,
        MatroskaVideoCodec.Mpeg1Video => "V_MPEG1"u8,
        MatroskaVideoCodec.Mpeg2Video => "V_MPEG2"u8,
        _ => throw new ArgumentOutOfRangeException(nameof(track), track.Codec, "The video codec has no Matroska writer mapping."),
    };

    /// <summary>Checks the dimensions, timing and codec initialization requirements.</summary>
    /// <param name="track">The requested track properties.</param>
    /// <exception cref="ArgumentOutOfRangeException">A dimension or duration cannot be represented.</exception>
    private static void ValidateTrack(in MatroskaVideoTrack track)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(track.Width, nameof(track));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(track.Height, nameof(track));
        ArgumentOutOfRangeException.ThrowIfNegative(track.DefaultFrameDuration.Ticks, nameof(track));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((ulong)track.DefaultFrameDuration.Ticks, ulong.MaxValue / NanosecondsPerTick, nameof(track));
        ValidateInitializationData(track);
    }

    /// <summary>Checks whether the Matroska mapping requires or forbids decoder initialization data.</summary>
    /// <param name="track">The codec and its supplied initialization bytes.</param>
    /// <exception cref="ArgumentException">The initialization data conflicts with the codec mapping.</exception>
    private static void ValidateInitializationData(in MatroskaVideoTrack track)
    {
        if (track.CodecPrivate.IsEmpty)
        {
            if (track.Codec is MatroskaVideoCodec.H264 or MatroskaVideoCodec.H265 or MatroskaVideoCodec.Ffv1 or MatroskaVideoCodec.Av1)
            {
                throw new ArgumentException("This codec requires a decoder configuration record.", nameof(track));
            }

            return;
        }

        if (track.Codec is MatroskaVideoCodec.MotionJpeg or MatroskaVideoCodec.Vp8 or MatroskaVideoCodec.Mpeg1Video or MatroskaVideoCodec.Mpeg2Video)
        {
            throw new ArgumentException("This codec does not specify private configuration data.", nameof(track));
        }
    }

    /// <summary>Checks all packet lengths, presentation order and required random-access flags before writing.</summary>
    /// <param name="frames">The source packets.</param>
    /// <param name="intraOnly">Whether every packet is an independently compressed image.</param>
    /// <param name="cancellationToken">Cancels the validation scan.</param>
    /// <exception cref="ArgumentOutOfRangeException">The frame list is empty or a packet length or timestamp is invalid.</exception>
    /// <exception cref="ArgumentException">A required key frame flag is missing.</exception>
    private static void ValidateFrames(ReadOnlySpan<MatroskaVideoFrame> frames, bool intraOnly, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(frames.Length, 0, nameof(frames));
        if (!frames[0].IsKeyFrame)
        {
            throw new ArgumentException("The first frame must be a key frame.", nameof(frames));
        }

        var previous = TimeSpan.Zero;
        foreach (ref readonly var frame in frames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentOutOfRangeException.ThrowIfEqual(frame.Data.Length, 0, nameof(frames));
            ArgumentOutOfRangeException.ThrowIfLessThan(frame.Timestamp, previous, nameof(frames));
            if (intraOnly && !frame.IsKeyFrame)
            {
                throw new ArgumentException("Motion JPEG frames must be marked as key frames.", nameof(frames));
            }

            previous = frame.Timestamp;
        }
    }

    /// <summary>Measures the finite Segment and calculates its optional duration fields.</summary>
    /// <param name="track">The validated track.</param>
    /// <param name="frames">The validated packets.</param>
    /// <param name="codecIdentifierLength">The wire length of the track's codec ID.</param>
    /// <param name="cancellationToken">Cancels the size scan.</param>
    /// <returns>The information needed before writing the Segment header.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The Segment is too large or too long.</exception>
    private static MatroskaVideoSegmentSize Measure(in MatroskaVideoTrack track, ReadOnlySpan<MatroskaVideoFrame> frames, int codecIdentifierLength, CancellationToken cancellationToken)
    {
        var frameNanoseconds = (ulong)track.DefaultFrameDuration.Ticks * NanosecondsPerTick;
        var size = MatroskaVideoHeaders.Measure(in track, codecIdentifierLength, frameNanoseconds) + MatroskaVideoClusters.Measure(frames, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, EbmlOutput.MaximumElementSize, nameof(frames));
        var lastMilliseconds = (ulong)MatroskaVideoClusters.Milliseconds(frames[^1].Timestamp);
        var endTicks = (lastMilliseconds * TimeSpan.TicksPerMillisecond) + (ulong)track.DefaultFrameDuration.Ticks;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(endTicks, (ulong)TimeSpan.MaxValue.Ticks, nameof(frames));
        var duration = frameNanoseconds == 0 ? 0 : (double)endTicks / TimeSpan.TicksPerMillisecond;
        return new(size, duration, frameNanoseconds);
    }
}
