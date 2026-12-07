// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>Decodes eight-bit lossless VP9 YCbCr keyframes and displays their stored reference pictures.</summary>
internal sealed class Vp9Decoder : VideoDecoder
{
    /// <summary>The most recent keyframe and its working storage. A keyframe refreshes every reference slot.</summary>
    private readonly Vp9Picture _picture = new();

    /// <summary>The spare output when the coded size differs from the track metadata.</summary>
    private VideoFrame? _resizedSpare;

    /// <summary>Whether the reference picture is valid.</summary>
    private bool _hasReference;

    /// <summary>Whether the reusable buffers have been released.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="Vp9Decoder"/> class.</summary>
    /// <param name="width">The initial width reported by the track.</param>
    /// <param name="height">The initial height reported by the track.</param>
    private Vp9Decoder(int width, int height)
        : base(width, height)
    {
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output) => Decode(packet, output, CancellationToken.None);

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output) => ArgumentNullException.ThrowIfNull(output);

    /// <inheritdoc/>
    public override void Reset() => _hasReference = false;

    /// <inheritdoc/>
    public override void Recycle(VideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (_disposed || frame.BitsPerSample != VideoFrame.ByteSampleBits)
        {
            return;
        }

        if (frame.Width == Width && frame.Height == Height)
        {
            base.Recycle(frame);
            return;
        }

        if (!MatchesPicture(frame))
        {
            return;
        }

        _resizedSpare = frame;
    }

    /// <summary>Creates a decoder for a VP9 picture track.</summary>
    /// <param name="track">The source track.</param>
    /// <returns>A decoder when the track identifies VP9 and declares positive dimensions.</returns>
    internal static Vp9Decoder? Create(MediaTrack track) => IsSupported(track) ? new(track.Width, track.Height) : null;

    /// <summary>Reports the number of pictures the decoder needs to keep from output order.</summary>
    /// <param name="track">The source track.</param>
    /// <returns>Zero for VP9 tracks, or -1 for unsupported track metadata.</returns>
    internal static int ReorderDepth(MediaTrack track) => IsSupported(track) ? 0 : -1;

    /// <summary>Decodes one VP9 picture or all the pictures indexed by an Annex B superframe.</summary>
    /// <param name="packet">The coded packet.</param>
    /// <param name="output">Receives pictures in display order.</param>
    /// <param name="cancellationToken">Cancels packet reconstruction.</param>
    /// <exception cref="ObjectDisposedException">The decoder was disposed.</exception>
    /// <exception cref="ArgumentNullException">The packet or output list is null.</exception>
    internal void Decode(MediaPacket packet, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();
        Span<int> lengths = stackalloc int[Vp9Superframe.MaximumFrames];
        var data = packet.Data;
        var count = Vp9Superframe.Read(data, lengths);
        var start = output.Count;
        try
        {
            foreach (var length in lengths[..count])
            {
                cancellationToken.ThrowIfCancellationRequested();
                DecodeFrame(data[..length], packet.Time, output, cancellationToken);
                data = data[length..];
            }
        }
        catch
        {
            if (count != 1)
            {
                // An earlier subframe may already have overwritten the reference.
                _hasReference = false;
            }

            while (output.Count > start)
            {
                Recycle(output[^1]);
                output.RemoveAt(output.Count - 1);
            }

            throw;
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (!disposing || _disposed)
        {
            return;
        }

        _disposed = true;
        _hasReference = false;
        _resizedSpare = null;
        _picture.Release();
    }

    /// <summary>Checks whether the container metadata identifies a VP9 picture track.</summary>
    /// <param name="track">The source track.</param>
    /// <returns>Whether a decoder can be created.</returns>
    private static bool IsSupported(MediaTrack track) => track is { Kind: MediaTrackKind.Video, Codec: MediaCodec.Vp9, Width: > 0, Height: > 0 };

    /// <summary>Decodes one bounded frame and outputs its display picture if requested.</summary>
    /// <param name="data">One coded frame.</param>
    /// <param name="time">The packet's presentation time.</param>
    /// <param name="output">Receives the completed picture.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    /// <exception cref="InvalidDataException">The frame displays a reference before any keyframe was decoded.</exception>
    private void DecodeFrame(ReadOnlySpan<byte> data, double time, List<VideoFrame> output, CancellationToken cancellationToken)
    {
        var header = Vp9HeaderReader.Read(data);
        if (header.Existing && !_hasReference)
        {
            throw new InvalidDataException("The VP9 frame displays an unavailable reference.");
        }

        if (!header.Existing)
        {
            Reconstruct(data[header.HeaderBytes..], header, cancellationToken);
        }

        if (!header.Show)
        {
            return;
        }

        var frame = RentDisplay(time);
        try
        {
            _picture.Display(frame, cancellationToken);
            output.Add(frame);
        }
        catch (OperationCanceledException)
        {
            Recycle(frame);
            throw;
        }
    }

    /// <summary>Reuses display storage at the current coded size.</summary>
    /// <param name="time">The presentation time.</param>
    /// <returns>The output frame to fill.</returns>
    private VideoFrame RentDisplay(double time)
    {
        var width = _picture.Width;
        var height = _picture.Height;
        if (width == Width && height == Height)
        {
            return RentFrame(width, height, time, _picture.HorizontalChromaShift, _picture.VerticalChromaShift, VideoFrame.ByteSampleBits);
        }

        var spare = _resizedSpare;
        _resizedSpare = null;
        if (spare is null || !MatchesPicture(spare))
        {
            return new(width, height, time, _picture.HorizontalChromaShift, _picture.VerticalChromaShift);
        }

        spare.Time = time;
        return spare;
    }

    /// <summary>Checks that a recycled display has the current picture's geometry and plane lengths.</summary>
    /// <param name="frame">The byte-sample picture to check.</param>
    /// <returns>Whether the current picture fits the frame.</returns>
    private bool MatchesPicture(VideoFrame frame) =>
        frame.Width == _picture.Width && frame.Height == _picture.Height
        && frame.HorizontalChromaShift == _picture.HorizontalChromaShift && frame.VerticalChromaShift == _picture.VerticalChromaShift;

    /// <summary>Reconstructs a keyframe before replacing the stored reference picture.</summary>
    /// <param name="data">The compressed header and tile data.</param>
    /// <param name="header">The parsed frame header.</param>
    /// <param name="cancellationToken">Cancels tile reconstruction.</param>
    private void Reconstruct(ReadOnlySpan<byte> data, Vp9FrameHeader header, CancellationToken cancellationToken)
    {
        Span<byte> coefficients = stackalloc byte[Vp9ProbabilityHeader.Coefficients];
        Span<byte> skips = stackalloc byte[Vp9ProbabilityHeader.Skips];
        Vp9ProbabilityHeader.Read(data[..header.ProbabilityBytes], coefficients, skips);
        _hasReference = false;
        _picture.Begin(header);
        Vp9Tiles.Decode(data[header.ProbabilityBytes..], header, _picture, coefficients, skips, cancellationToken);
        _hasReference = true;
    }
}
