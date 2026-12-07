// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Png;

/// <summary>Replays PNG Third Edition animation frames without interpreting display timing.</summary>
internal static class PngAnimation
{
    /// <summary>Counts validated animation frames, or returns one for a still PNG.</summary>
    /// <param name="source">The complete PNG datastream.</param>
    /// <param name="cancellationToken">Cancels chunk and frame validation.</param>
    /// <returns>The number of displayable frames.</returns>
    internal static int GetFrameCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var input = PngAnimationInput.Read(source, cancellationToken);
        var work = Inspect(source, in input, -1, opaque: false, cancellationToken);
        return Math.Max(1, work.Frames);
    }

    /// <summary>Reads the frame display delay defined in PNG Third Edition §11.3.6.2.</summary>
    /// <param name="source">The complete PNG datastream.</param>
    /// <param name="frameIndex">The zero-based animation frame, or zero for a still PNG.</param>
    /// <param name="cancellationToken">Cancels chunk and frame validation.</param>
    /// <returns>The delay rounded to the nearest tick, or zero for an untimed frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame index is out of range.</exception>
    internal static TimeSpan GetFrameDelay(ReadOnlySpan<byte> source, int frameIndex, CancellationToken cancellationToken)
    {
        const int DefaultDenominator = 100;
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        var input = PngAnimationInput.Read(source, cancellationToken);
        var reader = new PngAnimationReader(source, input.Start, input.Header.Size);
        var count = 0;
        var delay = TimeSpan.Zero;
        while (reader.TryRead(out var frame, cancellationToken))
        {
            if (count == frameIndex)
            {
                var control = frame.Control;
                var divisor = control.DelayDenominator == 0 ? DefaultDenominator : control.DelayDenominator;
                delay = new(((control.DelayNumerator * TimeSpan.TicksPerSecond) + (divisor >> 1)) / divisor);
            }

            count++;
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frameIndex, Math.Max(1, count));
        return delay;
    }

    /// <summary>Decodes a complete canvas as straight RGBA8 before the selected frame's disposal, without colour management.</summary>
    /// <param name="source">The complete PNG datastream.</param>
    /// <param name="frameIndex">The zero-based animation frame, or zero for a still PNG.</param>
    /// <param name="destination">The caller-owned canvas, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels frame validation, decoding or compositing.</param>
    /// <returns>The complete canvas dimensions, not the bounds of the selected frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame index or destination length is out of range.</exception>
    internal static ImageSize DecodeFrame(ReadOnlyMemory<byte> source, int frameIndex, Span<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        var input = PngAnimationInput.Read(source.Span, cancellationToken);
        var size = input.Header.Size;
        var byteCount = size.RgbaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, byteCount, nameof(destination));
        var opaque = PngFrameComposite.IsOpaque(input.Header, input.Data.Transparency.Data(source.Span));
        var work = Inspect(source.Span, in input, frameIndex, opaque, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frameIndex, Math.Max(1, work.Frames));
        if (work.Frames == 0)
        {
            return PngImage.Decode(source, destination, cancellationToken);
        }

        Replay(source, in input, work, frameIndex, destination[..byteCount], opaque, cancellationToken);
        return size;
    }

    /// <summary>Validates the entire frame sequence and sizes only the buffers used for the replay.</summary>
    /// <param name="source">The validated PNG input.</param>
    /// <param name="input">The shared layout and chunk positions.</param>
    /// <param name="lastFrame">The last frame to decode, or -1 to count only.</param>
    /// <param name="opaque">Whether the PNG layout guarantees full opacity.</param>
    /// <param name="cancellationToken">Cancels frame traversal.</param>
    /// <returns>The frame count and reusable buffer sizes.</returns>
    private static PngAnimationWork Inspect(ReadOnlySpan<byte> source, in PngAnimationInput input, int lastFrame, bool opaque, CancellationToken cancellationToken)
    {
        var reader = new PngAnimationReader(source, input.Start, input.Header.Size);
        var count = 0;
        var scratch = 0;
        var paletteEntries = input.Data.Palette.Length / PngData.PaletteStride;
        while (reader.TryRead(out var frame, cancellationToken))
        {
            if (count <= lastFrame)
            {
                var control = frame.Control;
                var header = input.Header with { Size = control.Size };
                var mode = PngFrameComposite.GetMode(in control, count == lastFrame, opaque);
                scratch = Math.Max(scratch, PngStreamingScanlines.GetScratchLength(header, mode, paletteEntries));
            }

            count++;
        }

        return new(count, scratch);
    }

    /// <summary>Reconstructs the selected canvas using one row workspace.</summary>
    /// <param name="source">The validated PNG input.</param>
    /// <param name="input">The shared layout and chunk positions.</param>
    /// <param name="work">The scratch sizes for this replay.</param>
    /// <param name="lastFrame">The frame to retain after replay.</param>
    /// <param name="canvas">The exact RGBA8 canvas.</param>
    /// <param name="opaque">Whether the PNG layout guarantees full opacity.</param>
    /// <param name="cancellationToken">Cancels replay.</param>
    private static void Replay(
        ReadOnlyMemory<byte> source,
        in PngAnimationInput input,
        PngAnimationWork work,
        int lastFrame,
        Span<byte> canvas,
        bool opaque,
        CancellationToken cancellationToken)
    {
        byte[]? rented = null;
        Span<byte> scratch = work.Scratch <= PngStreamingScanlines.StackBytes
            ? stackalloc byte[PngStreamingScanlines.StackBytes]
            : rented = ArrayPool<byte>.Shared.Rent(work.Scratch);
        try
        {
            DecodeFrames(source, in input, lastFrame, canvas, scratch[..work.Scratch], opaque, cancellationToken);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Decodes the frame prefix with one row workspace and one reusable inflater session.</summary>
    /// <param name="source">The validated PNG input.</param>
    /// <param name="input">The default image and shared palette.</param>
    /// <param name="lastFrame">The frame to retain after replay.</param>
    /// <param name="canvas">The caller's full RGBA canvas.</param>
    /// <param name="scratch">The reusable filter history and optional blend row.</param>
    /// <param name="opaque">Whether the PNG layout guarantees full opacity.</param>
    /// <param name="cancellationToken">Cancels inflation or pixel reconstruction.</param>
    private static void DecodeFrames(
        ReadOnlyMemory<byte> source,
        in PngAnimationInput input,
        int lastFrame,
        Span<byte> canvas,
        Span<byte> scratch,
        bool opaque,
        CancellationToken cancellationToken)
    {
        var reader = new PngAnimationReader(source.Span, input.Start, input.Header.Size);
        var data = input.Data;
        var alpha = data.Transparency.Data(source.Span);
        Span<uint> palette = stackalloc uint[PngData.MaxPaletteEntries];
        palette = PngImage.BuildPalette(source.Span, input.Header, in data, alpha, palette);
        var key = PngPixelFormat.ColorKey(alpha, input.Header);
        var frame = ReadFrame(ref reader, cancellationToken);
        var control = frame.Control;
        if (control.Size != input.Header.Size || PngFrameComposite.GetMode(in control, lastFrame == 0, opaque) != PngRowMode.Copy)
        {
            canvas.Clear();
        }

        var stride = input.Header.Size.Width * ImageSize.PixelBytes;
        var inflater = new PngRowInflater(source, frame.FirstPayload, frame.CompressedLength, cancellationToken);
        try
        {
            for (var index = 0; index <= lastFrame; index++)
            {
                control = frame.Control;
                var retain = index == lastFrame;
                var mode = PngFrameComposite.GetMode(in control, retain, opaque);
                var header = input.Header with { Size = control.Size };
                var output = new PngDecodedRaster(header, stride, key, mode, palette.Length);
                var offset = (control.Y * stride) + (control.X * ImageSize.PixelBytes);
                var rectangle = canvas[offset..];
                PngStreamingScanlines.DecodePasses(ref inflater, rectangle, in output, palette, scratch, cancellationToken);
                if (retain)
                {
                    return;
                }

                if (control.Disposal == PngFrameControl.Clear)
                {
                    PngFrameComposite.Clear(rectangle, stride, in control, cancellationToken);
                }

                frame = ReadFrame(ref reader, cancellationToken);
                inflater.Reset(source, frame.FirstPayload, frame.CompressedLength);
            }
        }
        finally
        {
            inflater.Dispose();
        }
    }

    /// <summary>Reads the next frame of the already validated replay prefix.</summary>
    /// <param name="reader">The current animation reader.</param>
    /// <param name="cancellationToken">Cancels frame traversal.</param>
    /// <returns>The next frame rectangle and compressed data.</returns>
    /// <exception cref="InvalidDataException">The frame sequence ends before the validated count.</exception>
    private static PngAnimationFrame ReadFrame(scoped ref PngAnimationReader reader, CancellationToken cancellationToken) => reader.TryRead(out var frame, cancellationToken)
        ? frame
        : throw new InvalidDataException("The PNG animation ends before the declared frame count.");
}
