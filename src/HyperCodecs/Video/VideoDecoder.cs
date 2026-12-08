// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs;

/// <summary>Turns the packets of one picture track into pictures. A decoder keeps what it needs from one packet to the next, so packets go in the order the file stores them.</summary>
[DebuggerDisplay("VideoDecoder: {Width}x{Height}")]
public abstract class VideoDecoder : IDisposable
{
    /// <summary>The most pictures kept for reuse.</summary>
    private const int MaximumSpare = 8;

    /// <summary>The pictures handed back to <see cref="Recycle"/> and not yet reused.</summary>
    private readonly List<VideoFrame> _spare = [];

    /// <summary>Initializes a new instance of the <see cref="VideoDecoder"/> class.</summary>
    /// <param name="width">The width of the pictures in pixels.</param>
    /// <param name="height">The height of the pictures in pixels.</param>
    protected VideoDecoder(int width, int height)
    {
        Width = width;
        Height = height;
    }

    /// <summary>Gets the width of the pictures in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height of the pictures in pixels.</summary>
    public int Height { get; }

    /// <summary>
    /// Gets or sets the most threads the decoder may use. The default is 1: the decoder uses the thread that calls it and no other. With more, the decoder
    /// keeps threads waiting between pictures until it is disposed. Pictures come out the same whatever the number. A decoder that works on several pictures
    /// at once (H.264 and H.265 reconstructed here) gives each picture back a few calls to <c>Decode</c> later than it otherwise would, and <c>Flush</c> gives
    /// back the rest. A damaged picture reports its error when the picture would have been given back, not when its packet is decoded.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int MaximumThreads
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            field = value;
        }
    } = 1;

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Hands back a picture the caller has finished with, so the decoder can fill it again instead of allocating one.</summary>
    /// <param name="frame">The picture.</param>
    /// <remarks>The caller must not use the picture afterwards, and must call this from the thread that decodes.</remarks>
    public virtual void Recycle(VideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Width == Width && frame.Height == Height)
        {
            RecycleFrame(frame);
        }
    }

    /// <summary>Decodes a packet and appends the pictures that are ready to be shown, in the order they are shown.</summary>
    /// <param name="packet">The packet.</param>
    /// <param name="output">Receives the pictures.</param>
    /// <exception cref="InvalidDataException">The packet is not valid for this coding.</exception>
    public abstract void Decode(MediaPacket packet, List<VideoFrame> output);

    /// <summary>Appends the pictures still held back for reordering, at the end of the stream.</summary>
    /// <param name="output">Receives the pictures.</param>
    public abstract void Flush(List<VideoFrame> output);

    /// <summary>Forgets what was kept from earlier packets, for decoding to start again at a key packet after a jump in the file.</summary>
    public abstract void Reset();

    /// <summary>Gets a picture to fill: one handed back to <see cref="Recycle"/> when it has the size, otherwise a new one.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="time">When the picture is shown, in seconds.</param>
    /// <returns>The picture.</returns>
    /// <remarks>The samples of a recycled picture are those it last held, so every sample must be written.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected VideoFrame RentFrame(int width, int height, double time) => RentFrame(width, height, time, 1, 1, VideoFrame.ByteSampleBits);

    /// <summary>Lets go of what the decoder holds.</summary>
    /// <param name="disposing"><see langword="true"/> when called from <see cref="Dispose()"/>.</param>
    protected abstract void Dispose(bool disposing);

    /// <summary>Retains a reusable frame after the decoder has checked its geometry.</summary>
    /// <param name="frame">The picture to reuse.</param>
    private protected void RecycleFrame(VideoFrame frame)
    {
        if (_spare.Count < MaximumSpare)
        {
            _spare.Add(frame);
        }
    }

    /// <summary>Gets a reusable picture with the specified chroma layout.</summary>
    /// <param name="width">The luma width.</param>
    /// <param name="height">The luma height.</param>
    /// <param name="time">When the picture is shown, in seconds.</param>
    /// <param name="horizontalShift">The log base 2 of the horizontal subsampling.</param>
    /// <param name="verticalShift">The log base 2 of the vertical subsampling.</param>
    /// <param name="bitsPerSample">The precision of each sample.</param>
    /// <returns>The picture to fill.</returns>
    private protected VideoFrame RentFrame(int width, int height, double time, int horizontalShift, int verticalShift, int bitsPerSample)
    {
        for (var index = _spare.Count - 1; index >= 0; index--)
        {
            var frame = _spare[index];
            if (frame.Width != width || frame.Height != height
                || frame.HorizontalChromaShift != horizontalShift || frame.VerticalChromaShift != verticalShift || frame.BitsPerSample != bitsPerSample)
            {
                continue;
            }

            _spare.RemoveAt(index);
            frame.Time = time;
            frame.SampleAspectRatio = default;
            return frame;
        }

        if (_spare.Count == MaximumSpare)
        {
            _spare.RemoveAt(0);
        }

        return new(width, height, time, horizontalShift, verticalShift, bitsPerSample);
    }
}
