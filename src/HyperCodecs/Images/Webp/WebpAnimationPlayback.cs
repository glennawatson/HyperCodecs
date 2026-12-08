// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Webp;

/// <summary>Replays a WebP animation into a packed, straight-alpha canvas.</summary>
internal static class WebpAnimationPlayback
{
    /// <summary>Reads the canvas dimensions without replaying an animation.</summary>
    /// <param name="source">The WebP input.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <returns>The decoded canvas dimensions.</returns>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken token)
    {
        var data = WebpContainer.DeclaredForm(source);
        return WebpContainer.TryOpenAnimation(data, token, out var animation) ? animation.Canvas : WebpImage.GetSize(data, token);
    }

    /// <summary>Counts display frames without decompressing image payloads.</summary>
    /// <param name="source">The WebP input.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <returns>One for a still image, or the number of ANMF chunks.</returns>
    /// <exception cref="InvalidDataException">The animation contains no frame.</exception>
    internal static int Count(ReadOnlySpan<byte> source, CancellationToken token)
    {
        var data = WebpContainer.DeclaredForm(source);
        if (!WebpContainer.TryOpenAnimation(data, token, out var animation))
        {
            _ = WebpImage.GetSize(data, token);
            return 1;
        }

        var position = animation.Start;
        var count = 0;
        while (WebpAnimation.TryRead(data, ref position, animation.Canvas, token, out _))
        {
            count++;
        }

        return count != 0 ? count : throw new InvalidDataException("WebP animation has no frames.");
    }

    /// <summary>Reads a frame's encoded millisecond delay.</summary>
    /// <param name="source">The WebP input.</param>
    /// <param name="frameIndex">The zero-based frame index.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <returns>The frame delay, or zero for a still image.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame index is not present.</exception>
    internal static TimeSpan GetDelay(ReadOnlySpan<byte> source, int frameIndex, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        var data = WebpContainer.DeclaredForm(source);
        if (!WebpContainer.TryOpenAnimation(data, token, out var animation))
        {
            _ = WebpImage.GetSize(data, token);
            ArgumentOutOfRangeException.ThrowIfNotEqual(frameIndex, 0);
            return TimeSpan.Zero;
        }

        var position = animation.Start;
        for (var index = 0; WebpAnimation.TryRead(data, ref position, animation.Canvas, token, out var frame); index++)
        {
            if (index == frameIndex)
            {
                return TimeSpan.FromMilliseconds(frame.Milliseconds);
            }
        }

        throw new ArgumentOutOfRangeException(nameof(frameIndex));
    }

    /// <summary>Writes the selected frame as displayed before its disposal operation.</summary>
    /// <param name="source">The WebP input.</param>
    /// <param name="frameIndex">The zero-based frame index.</param>
    /// <param name="destination">Receives the full packed canvas.</param>
    /// <param name="token">Cancels parsing, decoding and composition.</param>
    /// <returns>The canvas dimensions.</returns>
    internal static ImageSize Decode(ReadOnlyMemory<byte> source, int frameIndex, Span<byte> destination, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        var data = WebpContainer.DeclaredForm(source.Span);
        if (!WebpContainer.TryOpenAnimation(data, token, out var animation))
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(frameIndex, 0);
            return WebpImage.Decode(source, destination, token);
        }

        var length = animation.Canvas.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length);
        var plan = Select(data, animation, frameIndex, token);
        var output = destination[..length];
        if (plan.Clear)
        {
            WebpFrameComposite.Fill(output, animation.Background);
        }

        Replay(data, animation, plan, output, token);
        return animation.Canvas;
    }

    /// <summary>Finds the latest full replacement or cleared canvas before the requested display.</summary>
    /// <param name="data">The bounded WebP form.</param>
    /// <param name="animation">The global canvas controls.</param>
    /// <param name="frameIndex">The requested display index.</param>
    /// <param name="token">Cancels the scan.</param>
    /// <returns>The replay range and required reusable scratch.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame index is not present.</exception>
    private static ReplayPlan Select(ReadOnlySpan<byte> data, WebpAnimationInformation animation, int frameIndex, CancellationToken token)
    {
        var position = animation.Start;
        var plan = new ReplayPlan(position, 0, 0, Clear: true);
        for (var index = 0; WebpAnimation.TryRead(data, ref position, animation.Canvas, token, out var frame); index++)
        {
            var target = index == frameIndex;
            if (target || !frame.Dispose)
            {
                plan = AddFrame(plan, frame);
            }
            else if (frame.Layout.Size == animation.Canvas)
            {
                plan = new(position, 0, 0, Clear: true);
            }

            if (target)
            {
                return plan with { Last = frame.Start };
            }
        }

        throw new ArgumentOutOfRangeException(nameof(frameIndex));
    }

    /// <summary>Drops earlier work when a frame completely replaces the logical screen.</summary>
    /// <param name="prior">The plan through the previous frame.</param>
    /// <param name="frame">The next image to decode.</param>
    /// <returns>The updated replay plan.</returns>
    private static ReplayPlan AddFrame(ReplayPlan prior, in WebpAnimationPacket frame) => ReplacesCanvas(frame.Layout)
        ? new(frame.Start, 0, 0, Clear: false)
        : prior with { ScratchBytes = Math.Max(prior.ScratchBytes, frame.Layout.Size.RedGreenBlueAlphaByteCount) };

    /// <summary>Decodes the frames that leave content in the requested display.</summary>
    /// <param name="data">The bounded WebP form.</param>
    /// <param name="animation">The global canvas controls.</param>
    /// <param name="plan">The range, clear operation and workspace size.</param>
    /// <param name="output">The caller-owned canvas.</param>
    /// <param name="token">Cancels replay.</param>
    private static void Replay(ReadOnlySpan<byte> data, WebpAnimationInformation animation, ReplayPlan plan, Span<byte> output, CancellationToken token)
    {
        var rented = plan.ScratchBytes == 0 ? null : ArrayPool<byte>.Shared.Rent(plan.ScratchBytes);
        try
        {
            var position = plan.Start;
            while (true)
            {
                // Select found the last frame in this same data, so the walk always reaches it before the end.
                _ = WebpAnimation.TryRead(data, ref position, animation.Canvas, token, out var frame);
                if (frame.Start == plan.Last)
                {
                    Render(data, frame.Layout, output, rented, token);
                    return;
                }

                if (frame.Dispose)
                {
                    WebpFrameComposite.Dispose(frame.Layout, output, animation.Background, token);
                }
                else
                {
                    Render(data, frame.Layout, output, rented, token);
                }
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Decodes a frame directly or composes the decoded rectangle.</summary>
    /// <param name="data">The bounded WebP form.</param>
    /// <param name="layout">The frame rectangle and payload.</param>
    /// <param name="output">The destination canvas.</param>
    /// <param name="buffer">The reserved rectangle workspace, if needed.</param>
    /// <param name="token">Cancels rendering.</param>
    private static void Render(ReadOnlySpan<byte> data, in WebpFrameLayout layout, Span<byte> output, byte[]? buffer, CancellationToken token)
    {
        var raw = layout with { Blend = false };
        if (ReplacesCanvas(layout))
        {
            WebpImage.DecodeFrame(data, raw, output, token);
            return;
        }

        var rectangle = buffer.AsSpan(0, layout.Size.RedGreenBlueAlphaByteCount);
        WebpImage.DecodeFrame(data, raw, rectangle, token);
        WebpFrameComposite.Draw(rectangle, output, layout, token);
    }

    /// <summary>Checks whether the frame covers the screen and does not depend on earlier pixels.</summary>
    /// <param name="layout">The frame rectangle and blend mode.</param>
    /// <returns>Whether decoding directly into the screen is safe.</returns>
    private static bool ReplacesCanvas(in WebpFrameLayout layout) => layout.Size == layout.Canvas
        && (!layout.Blend || (layout.Image.Type == WebpChunk.Lossy && layout.Alpha.Type == 0));

    /// <summary>The work that affects one displayed frame.</summary>
    /// <param name="Start">The offset of the first chunk to replay.</param>
    /// <param name="Last">The selected image chunk offset.</param>
    /// <param name="ScratchBytes">The largest packed frame rectangle needed.</param>
    /// <param name="Clear">Whether to initialize the canvas before replay.</param>
    private readonly record struct ReplayPlan(int Start, int Last, int ScratchBytes, bool Clear);
}
