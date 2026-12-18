// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Gif;

/// <summary>Reads the composited table-based images in a GIF data stream.</summary>
internal static class GifAnimation
{
    /// <summary>Counts image descriptors without decompressing their pixels.</summary>
    /// <param name="source">The encoded GIF.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    /// <returns>The number of table-based images.</returns>
    internal static int GetFrameCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var screen = GifImage.Open(source, cancellationToken);
        return screen.Blocks.CountFrames(screen.Size, cancellationToken);
    }

    /// <summary>Reads the raw GIF89a Graphic Control Extension delay for a frame.</summary>
    /// <param name="source">The encoded GIF.</param>
    /// <param name="frameIndex">The zero-based table-based image index.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    /// <returns>The delay in hundredths of a second, or zero when no delay is specified.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame index is negative or exceeds the image count.</exception>
    internal static ushort GetFrameDelayCentiseconds(ReadOnlySpan<byte> source, int frameIndex, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        var screen = GifImage.Open(source, cancellationToken);
        var blocks = screen.Blocks;
        while (blocks.TryReadFrame(screen.Size, cancellationToken, out var frame))
        {
            if (frameIndex == 0)
            {
                return frame.Control.DelayCentiseconds;
            }

            blocks.SkipFrameData(frame, cancellationToken);
            frameIndex--;
        }

        throw new ArgumentOutOfRangeException(nameof(frameIndex));
    }

    /// <summary>Writes the canvas as displayed for the given GIF frame, before that frame's disposal.</summary>
    /// <param name="source">The encoded GIF.</param>
    /// <param name="frameIndex">The zero-based table-based image index.</param>
    /// <param name="destination">The packed logical screen pixels.</param>
    /// <param name="cancellationToken">Cancels scanning and decoding.</param>
    /// <returns>The logical screen dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame index is invalid or the destination is too short.</exception>
    internal static ImageSize DecodeFrame(ReadOnlySpan<byte> source, int frameIndex, Span<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        var screen = GifImage.Open(source, cancellationToken);
        var output = GifImage.GetOutput(destination, screen.Size);
        var blocks = screen.Blocks;
        if (!blocks.TryReadFrame(screen.Size, cancellationToken, out var first))
        {
            throw new ArgumentOutOfRangeException(nameof(frameIndex));
        }

        if (frameIndex == 0)
        {
            return GifImage.WriteFirstFrame(blocks, first, screen, output, cancellationToken);
        }

        InitializeCanvas(first, screen, output);
        blocks = ApplyPreviousFrame(blocks, first, screen, output, cancellationToken);
        for (var index = 1; blocks.TryReadFrame(screen.Size, cancellationToken, out var frame); index++)
        {
            if (index == frameIndex)
            {
                blocks = GifImage.WriteFrame(blocks, frame, screen, output, composite: true, cancellationToken);
                _ = blocks.CountFrames(screen.Size, cancellationToken);
                return screen.Size;
            }

            blocks = ApplyPreviousFrame(blocks, frame, screen, output, cancellationToken);
        }

        throw new ArgumentOutOfRangeException(nameof(frameIndex));
    }

    /// <summary>Initializes pixels that the first kept image or its background disposal will not replace.</summary>
    /// <param name="first">The first image descriptor.</param>
    /// <param name="screen">The logical screen and global palette.</param>
    /// <param name="output">The logical screen canvas.</param>
    private static void InitializeCanvas(scoped in GifFrame first, scoped GifScreen screen, Span<uint> output)
    {
        if (!first.Covers(screen.Size) || first.Control.TransparentIndex >= 0 || first.Control.Disposal == GifDisposal.RestorePrevious)
        {
            output.Fill(GifColours.ReadBackground(screen.GlobalPalette, screen.BackgroundIndex, first.Control.TransparentIndex));
        }
    }

    /// <summary>Applies the canvas state left after an earlier frame has stopped displaying.</summary>
    /// <param name="blocks">The stream after the frame descriptor.</param>
    /// <param name="frame">The earlier frame.</param>
    /// <param name="screen">The logical screen and global palette.</param>
    /// <param name="output">The existing logical screen canvas.</param>
    /// <param name="cancellationToken">Cancels parsing and composition.</param>
    /// <returns>The stream immediately after the earlier frame data.</returns>
    private static GifBlocks ApplyPreviousFrame(GifBlocks blocks, scoped in GifFrame frame, scoped GifScreen screen, scoped Span<uint> output, CancellationToken cancellationToken)
    {
        // GIF89a §23, Graphic Control Extension: replacement followed by restoration does not
        // affect the canvas beyond the restoration itself. Validate framing but skip decompression.
        switch (frame.Control.Disposal)
        {
            case GifDisposal.RestoreBackground:
            {
                blocks.SkipFrameData(frame, cancellationToken);
                RestoreBackground(frame, screen, output, cancellationToken);
                return blocks;
            }

            case GifDisposal.RestorePrevious:
            {
                blocks.SkipFrameData(frame, cancellationToken);
                return blocks;
            }

            default:
            {
                return GifImage.WriteFrame(blocks, frame, screen, output, composite: true, cancellationToken);
            }
        }
    }

    /// <summary>Fills a disposed image rectangle with the global background colour.</summary>
    /// <param name="frame">The disposed image rectangle.</param>
    /// <param name="screen">The logical screen and global palette.</param>
    /// <param name="output">The existing logical screen canvas.</param>
    /// <param name="cancellationToken">Cancels the fill between rows.</param>
    private static void RestoreBackground(scoped in GifFrame frame, scoped GifScreen screen, Span<uint> output, CancellationToken cancellationToken)
    {
        // GIF89a §18, Logical Screen Descriptor: this index belongs to the global table, not the local one.
        var background = GifColours.ReadBackground(screen.GlobalPalette, screen.BackgroundIndex, -1);
        if (frame.Covers(screen.Size))
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.Fill(background);
            return;
        }

        var stride = screen.Size.Width;
        for (var row = 0; row < frame.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.Slice(((frame.Top + row) * stride) + frame.Left, frame.Width).Fill(background);
        }
    }
}
