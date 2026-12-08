// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Gif;
using HyperCodecs.Images.Png;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Images;

/// <summary>Reads display frames in GIF, PNG and WebP images.</summary>
public static class ImageFrames
{
    /// <summary>The error for input outside the supported formats.</summary>
    private const string UnsupportedFormat = "Frame access supports GIF, PNG and WebP.";

    /// <summary>The number of milliseconds in a GIF delay unit.</summary>
    private const int MillisecondsPerCentisecond = 10;

    /// <summary>Counts displayable frames without decoding their pixels.</summary>
    /// <param name="source">The encoded GIF, PNG or WebP. A still image has one frame.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    /// <returns>The number of displayable frames.</returns>
    /// <exception cref="NotSupportedException">The image format is not supported.</exception>
    public static int GetCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (PngImage.Matches(source))
        {
            return PngAnimation.GetFrameCount(source, cancellationToken);
        }

        if (WebpImage.Matches(source))
        {
            return WebpAnimationPlayback.Count(source, cancellationToken);
        }

        return GifImage.Matches(source)
            ? GifAnimation.GetFrameCount(source, cancellationToken)
            : throw new NotSupportedException(UnsupportedFormat);
    }

    /// <summary>Reads a display frame's encoded delay, without applying a playback minimum.</summary>
    /// <param name="source">The encoded GIF, PNG or WebP.</param>
    /// <param name="frameIndex">The zero-based display frame index.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    /// <returns>The frame delay. Untimed frames return zero.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame index is out of range.</exception>
    /// <exception cref="NotSupportedException">The image format is not supported.</exception>
    public static TimeSpan GetDelay(ReadOnlySpan<byte> source, int frameIndex, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (PngImage.Matches(source))
        {
            return PngAnimation.GetFrameDelay(source, frameIndex, cancellationToken);
        }

        if (WebpImage.Matches(source))
        {
            return WebpAnimationPlayback.GetDelay(source, frameIndex, cancellationToken);
        }

        return GifImage.Matches(source)
            ? TimeSpan.FromMilliseconds(GifAnimation.GetFrameDelayCentiseconds(source, frameIndex, cancellationToken) * MillisecondsPerCentisecond)
            : throw new NotSupportedException(UnsupportedFormat);
    }

    /// <summary>Decodes a composited display frame into a caller-owned buffer.</summary>
    /// <param name="source">The encoded GIF, PNG or WebP.</param>
    /// <param name="frameIndex">The zero-based display frame index.</param>
    /// <param name="destination">The buffer for packed, top-down, straight-alpha RGBA8 pixels.</param>
    /// <param name="cancellationToken">Cancels scanning and decoding.</param>
    /// <returns>The dimensions of the complete canvas.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame index is out of range or the buffer is too short.</exception>
    /// <exception cref="NotSupportedException">The image format is not supported.</exception>
    public static ImageSize Decode(ReadOnlyMemory<byte> source, int frameIndex, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (PngImage.Matches(source.Span))
        {
            return PngAnimation.DecodeFrame(source, frameIndex, destination, cancellationToken);
        }

        if (WebpImage.Matches(source.Span))
        {
            return WebpAnimationPlayback.Decode(source, frameIndex, destination, cancellationToken);
        }

        return GifImage.Matches(source.Span)
            ? GifAnimation.DecodeFrame(source.Span, frameIndex, destination, cancellationToken)
            : throw new NotSupportedException(UnsupportedFormat);
    }

    /// <summary>Decodes a composited display frame into a new RGBA8 image.</summary>
    /// <param name="source">The encoded GIF, PNG or WebP.</param>
    /// <param name="frameIndex">The zero-based display frame index.</param>
    /// <param name="cancellationToken">Cancels scanning and decoding.</param>
    /// <returns>The entire display canvas before disposal of the selected frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame index is out of range.</exception>
    /// <exception cref="NotSupportedException">The image format is not supported.</exception>
    public static RedGreenBlueAlphaImage Load(ReadOnlyMemory<byte> source, int frameIndex, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        var size = GetSize(source.Span, cancellationToken);
        var pixels = GC.AllocateUninitializedArray<byte>(size.RedGreenBlueAlphaByteCount);
        _ = Decode(source, frameIndex, pixels, cancellationToken);
        return new(size, pixels);
    }

    /// <summary>Reads the canvas dimensions without scanning or decoding frames.</summary>
    /// <param name="source">The encoded GIF, PNG or WebP.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The canvas dimensions.</returns>
    /// <exception cref="NotSupportedException">The image format is not supported.</exception>
    public static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (PngImage.Matches(source))
        {
            return PngImage.GetSize(source, cancellationToken);
        }

        if (WebpImage.Matches(source))
        {
            return WebpAnimationPlayback.GetSize(source, cancellationToken);
        }

        return GifImage.Matches(source)
            ? GifImage.GetSize(source, cancellationToken)
            : throw new NotSupportedException(UnsupportedFormat);
    }
}
