// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Video.Avi;

/// <summary>The validated geometry and chunk lengths of an AVI 1.0 file.</summary>
/// <param name="Size">The video dimensions.</param>
/// <param name="Rate">The exact rate and scale of the video stream.</param>
/// <param name="Count">The number of frames.</param>
/// <param name="FrameBytes">The payload length of a frame chunk.</param>
/// <param name="MoviLength">The size field of the movi list.</param>
/// <param name="IndexLength">The size field of the idx1 chunk.</param>
/// <param name="RiffLength">The size field of the outer RIFF chunk.</param>
/// <param name="MicrosecondsPerFrame">The rounded frame interval used by the main AVI header.</param>
/// <param name="MaximumBytesPerSecond">The rounded-up maximum byte rate of the movie chunks.</param>
internal readonly record struct AviLayout(
    ImageSize Size,
    AviFrameRate Rate,
    int Count,
    uint FrameBytes,
    uint MoviLength,
    uint IndexLength,
    uint RiffLength,
    uint MicrosecondsPerFrame,
    uint MaximumBytesPerSecond)
{
    /// <summary>The number of microseconds in a second.</summary>
    private const ulong MicrosecondsPerSecond = 1_000_000;

    /// <summary>Gets the length of a packed BGRX row.</summary>
    internal int RowBytes => Size.Width * PixelSizes.RgbaBytes;

    /// <summary>Gets the size of a complete frame chunk including its header.</summary>
    internal uint FrameChunkBytes => AviHeaders.ChunkHeaderLength + FrameBytes;

    /// <summary>Calculates every length before writing to the caller's buffer.</summary>
    /// <param name="size">The dimensions of each frame.</param>
    /// <param name="frameCount">The number of complete frames.</param>
    /// <param name="rate">The rational frame rate.</param>
    /// <returns>The validated sizes and timing for header and index output.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension, frame count, file length or rate cannot be represented.</exception>
    internal static AviLayout Create(ImageSize size, int frameCount, AviFrameRate rate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        var frameBytes = CalculateFrameBytes(size);
        var frameChunkBytes = AviHeaders.ChunkHeaderLength + frameBytes;
        var frameDataLength = (ulong)frameChunkBytes * (uint)frameCount;
        var moviLength = sizeof(uint) + frameDataLength;
        var indexLength = (ulong)AviIndex.EntryLength * (uint)frameCount;
        var fileLength = AviHeaders.Length + frameDataLength + AviHeaders.ChunkHeaderLength + indexLength;
        var riffLength = fileLength - AviHeaders.ChunkHeaderLength;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(riffLength, uint.MaxValue, nameof(frameCount));

        return new(size, rate, frameCount, frameBytes, (uint)moviLength, (uint)indexLength, (uint)riffLength, CalculateInterval(rate), CalculateByteRate(rate, frameChunkBytes));
    }

    /// <summary>Calculates the size of a bottom-up RGB32 DIB without row padding.</summary>
    /// <param name="size">The source dimensions.</param>
    /// <returns>The number of bytes in one frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension or the total frame size exceeds its supported range.</exception>
    internal static uint CalculateFrameBytes(ImageSize size)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, short.MaxValue, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, short.MaxValue, nameof(size));
        var bytes = (long)size.Width * size.Height * PixelSizes.RgbaBytes;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bytes, int.MaxValue, nameof(size));
        return (uint)bytes;
    }

    /// <summary>Computes dwMicroSecPerFrame by rounding the exact rational duration.</summary>
    /// <param name="rate">The exact frame rate.</param>
    /// <returns>The frame duration rounded to the nearest microsecond.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The rate is zero or its duration cannot be represented.</exception>
    internal static uint CalculateInterval(AviFrameRate rate)
    {
        ArgumentOutOfRangeException.ThrowIfZero(rate.Numerator, nameof(rate));
        ArgumentOutOfRangeException.ThrowIfZero(rate.Denominator, nameof(rate));
        var interval = ((MicrosecondsPerSecond * rate.Denominator) + (rate.Numerator >> 1)) / rate.Numerator;
        ArgumentOutOfRangeException.ThrowIfZero(interval, nameof(rate));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(interval, uint.MaxValue, nameof(rate));
        return (uint)interval;
    }

    /// <summary>Computes dwMaxBytesPerSec using the on-disk frame chunk length.</summary>
    /// <param name="rate">The validated frame rate.</param>
    /// <param name="frameChunkBytes">The frame payload and chunk header length.</param>
    /// <returns>The AVI main header's approximate maximum data rate.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The byte rate cannot fit the AVI main header.</exception>
    internal static uint CalculateByteRate(AviFrameRate rate, uint frameChunkBytes)
    {
        var byteRate = (((ulong)frameChunkBytes * rate.Numerator) + rate.Denominator - 1) / rate.Denominator;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(byteRate, uint.MaxValue, nameof(rate));
        return (uint)byteRate;
    }
}
