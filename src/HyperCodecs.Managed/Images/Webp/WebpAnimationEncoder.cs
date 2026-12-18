// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Writes a lossless WebP animation, streaming each VP8L frame to a seekable destination.</summary>
public static class WebpAnimationEncoder
{
    /// <summary>The fixed stream write window, reused for every compressed frame.</summary>
    private const int WindowBytes = 8192;

    /// <summary>The frame replacement flag in ANMF.</summary>
    private const int Replace = 0x02;

    /// <summary>The maximum encoded frame delay.</summary>
    private const long MaximumDelay = (long)WebpAnimationEncoding.MaximumUInt24 * TimeSpan.TicksPerMillisecond;

    /// <summary>Writes lossless image rectangles and their display controls.</summary>
    /// <param name="frames">The frames in display order, with delays rounded down to milliseconds.</param>
    /// <param name="size">The logical screen dimensions.</param>
    /// <param name="loops">The number of iterations, or zero for indefinite looping.</param>
    /// <param name="backgroundAlphaRedGreenBlue">The packed 0xAARRGGBB colour used for initialization and disposal.</param>
    /// <param name="destination">A writable, seekable stream at the output origin, left open.</param>
    /// <param name="cancellationToken">Cancels encoding; the output may be incomplete.</param>
    /// <exception cref="InvalidOperationException">The animation cannot fit in a WebP RIFF form.</exception>
    public static void Encode(
        ReadOnlySpan<WebpAnimationFrame> frames,
        ImageSize size,
        ushort loops,
        uint backgroundAlphaRedGreenBlue,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(destination.CanSeek && destination.CanWrite, true, nameof(destination));
        Validate(frames, size, cancellationToken);

        var start = destination.Position;
        Span<byte> window = stackalloc byte[WindowBytes];
        var header = window[..WebpAnimationEncoding.HeaderBytes];
        WebpAnimationEncoding.WriteHeader(header, size, 0, false, loops, backgroundAlphaRedGreenBlue);
        destination.Write(header);
        var alpha = WriteFrames(frames, new(destination, window), cancellationToken);
        var end = destination.Position;
        var length = end - start - WebpChunk.HeaderBytes;
        if (length > WebpAnimationEncoding.MaximumRiffSize)
        {
            throw new InvalidOperationException("The encoded animation exceeds the WebP RIFF size limit.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        WebpAnimationEncoding.WriteHeader(header, size, (uint)length, alpha, loops, backgroundAlphaRedGreenBlue);
        destination.Position = start;
        destination.Write(header);
        destination.Position = end;
    }

    /// <summary>Checks the caller's canvas and every rectangle before writing any header.</summary>
    /// <param name="frames">The frames that will be written.</param>
    /// <param name="size">The canvas dimensions.</param>
    /// <param name="token">Cancels between frames.</param>
    private static void Validate(ReadOnlySpan<WebpAnimationFrame> frames, ImageSize size, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frames.Length);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width - 1, WebpAnimationEncoding.MaximumUInt24);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height - 1, WebpAnimationEncoding.MaximumUInt24);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)size.Width * size.Height, uint.MaxValue);
        foreach (ref readonly var frame in frames)
        {
            token.ThrowIfCancellationRequested();
            ValidateFrame(frame, size);
        }
    }

    /// <summary>Validates a VP8L rectangle and the timing and placement fields.</summary>
    /// <param name="frame">The caller's frame.</param>
    /// <param name="size">The canvas dimensions.</param>
    private static void ValidateFrame(in WebpAnimationFrame frame, ImageSize size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame.X);
        ArgumentOutOfRangeException.ThrowIfNegative(frame.Y);
        ArgumentOutOfRangeException.ThrowIfNotEqual((frame.X | frame.Y) & 1, 0, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frame.Size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frame.Size.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Size.Width, Math.Min(WebpEncoder.MaximumDimension, size.Width - frame.X));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Size.Height, Math.Min(WebpEncoder.MaximumDimension, size.Height - frame.Y));
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.Pixels.Length, frame.Size.RedGreenBlueAlphaByteCount);
        ArgumentOutOfRangeException.ThrowIfNegative(frame.Delay.Ticks);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Delay.Ticks, MaximumDelay);
    }

    /// <summary>Encodes each frame once and gathers the final alpha-use flag.</summary>
    /// <param name="frames">The validated frame list.</param>
    /// <param name="output">The reusable stream window.</param>
    /// <param name="token">Cancels frame encoding.</param>
    /// <returns>Whether a frame uses alpha.</returns>
    private static bool WriteFrames(ReadOnlySpan<WebpAnimationFrame> frames, scoped WebpEncodeOutput output, CancellationToken token)
    {
        var alpha = false;
        foreach (ref readonly var frame in frames)
        {
            token.ThrowIfCancellationRequested();
            var flags = (byte)((frame.Blend ? 0 : Replace) | (frame.DisposeToBackground ? 1 : 0));
            var delay = (int)(frame.Delay.Ticks / TimeSpan.TicksPerMillisecond);
            alpha |= WebpEncoder.EncodeImage(frame.Pixels.Span, frame.Size, new(true, frame.X >> 1, frame.Y >> 1, delay, flags), output, token);
        }

        return alpha;
    }
}
