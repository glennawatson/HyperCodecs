// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Video.Avi;

/// <summary>Writes AVI 1.0 files with one uncompressed RGB video stream.</summary>
public static class AviEncoder
{
    /// <summary>Appends an indexed AVI file, preserving RGB and dropping alpha without compositing.</summary>
    /// <param name="frames">Packed top-down RGBA8 frames in playback order. Each frame has the same dimensions.</param>
    /// <param name="size">The positive dimensions, limited by the signed 16-bit AVI stream rectangle.</param>
    /// <param name="frameRate">The fixed frame rate.</param>
    /// <param name="destination">The forward-only writer receiving the AVI file.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may already contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">No frames were supplied, a frame has the wrong length, or a dimension, rate or size does not fit the AVI fields.</exception>
    public static void Encode(ReadOnlySpan<ReadOnlyMemory<byte>> frames, ImageSize size, AviFrameRate frameRate, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var layout = AviLayout.Create(size, frames.Length, frameRate);
        ValidateFrames(frames, layout.FrameBytes, cancellationToken);

        AviHeaders.Write(layout, destination);
        foreach (var frame in frames)
        {
            AviRaster.WriteFrame(frame.Span, layout, destination, cancellationToken);
        }

        AviIndex.Write(layout, destination, cancellationToken);
    }

    /// <summary>Checks all frame lengths before any output.</summary>
    /// <param name="frames">The input frames.</param>
    /// <param name="frameBytes">The exact byte count of each frame.</param>
    /// <param name="cancellationToken">Cancels validation between frames.</param>
    /// <exception cref="ArgumentOutOfRangeException">A frame does not match the supplied dimensions.</exception>
    private static void ValidateFrames(ReadOnlySpan<ReadOnlyMemory<byte>> frames, uint frameBytes, CancellationToken cancellationToken)
    {
        foreach (var frame in frames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentOutOfRangeException.ThrowIfNotEqual((uint)frame.Length, frameBytes, nameof(frames));
        }
    }
}
