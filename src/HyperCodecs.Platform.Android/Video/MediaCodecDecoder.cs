// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;

namespace HyperCodecs.Platform.Video.AndroidMedia;

/// <summary>Queues Annex B packets and drains Android MediaCodec output in presentation order.</summary>
/// <typeparam name="TApi">Android system calls.</typeparam>
[DebuggerDisplay("MediaCodecDecoder: {Width}x{Height}")]
internal sealed class MediaCodecDecoder<TApi> : VideoDecoder
    where TApi : IMediaCodec
{
    /// <summary>Microseconds per second.</summary>
    private const double Microseconds = 1_000_000;

    /// <summary>Maximum duration of one dequeue call.</summary>
    private const long WaitMicroseconds = 10_000;

    /// <summary>Bounds a stalled decoder to five seconds.</summary>
    private const int Attempts = 500;

    /// <summary>NDK end of stream flag.</summary>
    private const uint EndOfStream = 4;

    /// <summary>Packet conversion buffer reused between calls.</summary>
    private readonly ArrayBufferWriter<byte> _stream = new();

    /// <summary>Length prefix size of each NAL unit.</summary>
    private readonly int _lengthSize;

    /// <summary>Started decoder owned by this instance.</summary>
    private readonly MediaCodecHandle<TApi> _codec;

    /// <summary>Only one dequeued buffer is accessed at a time.</summary>
    private readonly MediaCodecBuffer _buffer = new();

    /// <summary>Most recent format change.</summary>
    private PictureLayout _layout;

    /// <summary>Initializes a new instance of the <see cref="MediaCodecDecoder{TApi}"/> class.</summary>
    /// <param name="track">Video track.</param>
    /// <param name="codec">Started decoder.</param>
    /// <param name="lengthSize">NAL length prefix size.</param>
    private MediaCodecDecoder(MediaTrack track, nint codec, int lengthSize)
        : base(track.Width, track.Height)
    {
        _codec = new(codec);
        _lengthSize = lengthSize;
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        _stream.ResetWrittenCount();
        if (!AnnexB.WriteUnits(packet.Data, _lengthSize, _stream))
        {
            throw new InvalidDataException("A packet of pictures is not valid.");
        }

        Submit(_stream.WrittenSpan, (ulong)(packet.Time * Microseconds), 0, output);
        _ = Drain(output, 0);
    }

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        Submit([], 0, EndOfStream, output);
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            if (!Drain(output, WaitMicroseconds))
            {
                continue;
            }

            Reset();
            return;
        }

        throw new InvalidDataException("MediaCodec did not finish draining.");
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        ObjectDisposedException.ThrowIf(_codec.IsClosed, this);
        if (TApi.Flush(_codec) != 0)
        {
            throw new InvalidDataException("MediaCodec could not reset.");
        }
    }

    /// <summary>Opens a hardware decoder for a supported track.</summary>
    /// <param name="track">Video track.</param>
    /// <param name="failure">Reason no decoder could be opened.</param>
    /// <returns>Started decoder or null.</returns>
    internal static MediaCodecDecoder<TApi>? TryCreate(MediaTrack track, out DecoderFailure failure)
    {
        ArgumentNullException.ThrowIfNull(track);
        const int MinimumApi = 29;
        failure = new("The track is not one MediaCodec can be given", 0);
        if (!TApi.Supports(MinimumApi) || track.Kind != MediaTrackKind.Video
            || track.Width <= 0 || track.Height <= 0 || track.Codec is not (MediaCodec.H264 or MediaCodec.H265))
        {
            return null;
        }

        var config = track.Configuration.Span;
        var lengthSize = AnnexB.LengthSize(track.Codec, config);
        if (lengthSize == 0)
        {
            return null;
        }

        var sets = new ArrayBufferWriter<byte>();
        if (!AnnexB.WriteParameterSets(track.Codec, config, sets))
        {
            return null;
        }

        var codec = ConfigureMediaCodec.Open<TApi>(track, sets.WrittenSpan, out failure);
        return codec == 0 ? null : new(track, codec, lengthSize);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        _buffer.Dispose();
        _codec.Dispose();
    }

    /// <summary>Copies the packet into a codec-owned buffer, draining pictures when the queue fills.</summary>
    /// <param name="data">Annex B bytes.</param>
    /// <param name="time">Presentation timestamp in microseconds.</param>
    /// <param name="flags">Packet flags.</param>
    /// <param name="output">Completed pictures.</param>
    /// <exception cref="InvalidDataException">The codec rejected a packet.</exception>
    private void Submit(ReadOnlySpan<byte> data, ulong time, uint flags, List<VideoFrame> output)
    {
        ObjectDisposedException.ThrowIf(_codec.IsClosed, this);
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var index = TApi.DequeueInput(_codec, WaitMicroseconds);
            if (index == -1)
            {
                _ = Drain(output, 0);
                continue;
            }

            if (index < 0)
            {
                break;
            }

            var buffer = TApi.Input(_codec, (nuint)index, out var capacity);
            if (buffer == 0 || (nuint)data.Length > capacity)
            {
                throw new InvalidDataException("The MediaCodec input buffer cannot hold the packet.");
            }

            _buffer.Bind(buffer, data.Length);
            _buffer.WriteSpan(0, data);
            if (TApi.Queue(_codec, (nuint)index, 0, (nuint)data.Length, time, flags) == 0)
            {
                return;
            }

            break;
        }

        throw new InvalidDataException("MediaCodec did not accept the packet.");
    }

    /// <summary>Consumes available decoder output and releases each buffer even on copy failure.</summary>
    /// <param name="output">Destination pictures.</param>
    /// <param name="wait">Initial timeout in microseconds.</param>
    /// <returns>Whether the end of stream was received.</returns>
    /// <exception cref="InvalidDataException">The decoder failed.</exception>
    private bool Drain(List<VideoFrame> output, long wait)
    {
        const int FormatChanged = -2;
        const int BuffersChanged = -3;
        while (true)
        {
            var index = TApi.DequeueOutput(_codec, out var info, wait);
            if (index == FormatChanged)
            {
                _layout = CopyMediaPicture.Layout(_codec);
                continue;
            }

            if (index == BuffersChanged)
            {
                continue;
            }

            if (index == -1)
            {
                return false;
            }

            if (index < 0)
            {
                throw new InvalidDataException("MediaCodec could not dequeue a picture.");
            }

            try
            {
                if (info.Size > 0)
                {
                    output.Add(ReadPicture((nuint)index, info));
                }
            }
            finally
            {
                _ = TApi.Release(_codec, (nuint)index, 0);
            }

            if ((info.Flags & EndOfStream) != 0)
            {
                return true;
            }

            wait = 0;
        }
    }

    /// <summary>Copies the mapped output before its index returns to the codec.</summary>
    /// <param name="index">Output buffer index.</param>
    /// <param name="info">Decoded picture metadata.</param>
    /// <returns>Owned picture.</returns>
    /// <exception cref="InvalidDataException">The decoder returned an inaccessible picture.</exception>
    private VideoFrame ReadPicture(nuint index, in CodecBufferInfo info)
    {
        // Through API 35 the size returned by getOutputBuffer is unreliable. The queue reports the actual payload.
        const int ReliableCapacityApi = 36;
        var buffer = TApi.Output(_codec, index, out var capacity);
        if (buffer == 0 || info.Offset < 0 || info.Size > int.MaxValue - info.Offset
            || (TApi.Supports(ReliableCapacityApi) && (nuint)(info.Offset + info.Size) > capacity))
        {
            throw new InvalidDataException("MediaCodec returned no readable picture.");
        }

        if (_layout.Stride == 0)
        {
            _layout = CopyMediaPicture.Layout(_codec);
        }

        var frame = RentFrame(Width, Height, info.Time / Microseconds);
        _buffer.Bind(buffer, info.Offset + info.Size);
        CopyMediaPicture.Copy(_buffer, info.Offset, _layout, frame);
        return frame;
    }
}
