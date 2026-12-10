// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Paints gradients into areas of premultiplied images. Working memory is one row of colours from the shared pool.</summary>
public static class ImageGradients
{
    /// <summary>Paints a gradient into an area of a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="area">The area, clipped to the frame.</param>
    /// <param name="gradient">The gradient, in pixel coordinates.</param>
    /// <param name="blend">How the gradient meets what is beneath.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Fill(ImageFrame frame, ImageRectangle area, ImageGradient gradient, ImageBlendMode blend, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Fill(frame.Pixels, frame.Layout, area, gradient, blend, cancellationToken);
    }

    /// <summary>Paints a gradient into an area of a premultiplied buffer.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="layout">The dimensions and row pitch.</param>
    /// <param name="area">The area, clipped to the image.</param>
    /// <param name="gradient">The gradient, in pixel coordinates.</param>
    /// <param name="blend">How the gradient meets what is beneath.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer, or the blend is unknown.</exception>
    public static void Fill(Span<byte> pixels, ImageBufferLayout layout, ImageRectangle area, ImageGradient gradient, ImageBlendMode blend, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(gradient);
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        if ((uint)blend > (uint)ImageBlendMode.Plus)
        {
            throw new ArgumentOutOfRangeException(nameof(blend), blend, "The blend mode is not known.");
        }

        var clipped = FrameArea.Clip(area, layout.Size);
        if (clipped.Width <= 0 || clipped.Height <= 0)
        {
            return;
        }

        var colors = ArrayPool<uint>.Shared.Rent(clipped.Width);
        var full = blend == ImageBlendMode.SourceOver ? ArrayPool<byte>.Shared.Rent(clipped.Width) : [];
        try
        {
            full.AsSpan(0, full.Length == 0 ? 0 : clipped.Width).Fill(byte.MaxValue);
            for (var row = clipped.Y; row < clipped.Y + clipped.Height; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var run = colors.AsSpan(0, clipped.Width);
                GradientRows.Write(gradient, row, clipped.X, run);
                var target = FrameLayout.Row(pixels, layout, row).Slice(clipped.X * FramePixel.Bytes, clipped.Width * FramePixel.Bytes);
                Lay(target, MemoryMarshal.AsBytes(run), full.AsSpan(0, full.Length == 0 ? 0 : clipped.Width), blend);
            }
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(colors);
            if (full.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(full);
            }
        }
    }

    /// <summary>Lays a row of colours on a row of pixels.</summary>
    /// <param name="target">The pixels.</param>
    /// <param name="colors">The colours.</param>
    /// <param name="full">A row of full coverage, for laying over.</param>
    /// <param name="blend">How they meet.</param>
    private static void Lay(Span<byte> target, ReadOnlySpan<byte> colors, ReadOnlySpan<byte> full, ImageBlendMode blend)
    {
        switch (blend)
        {
            case ImageBlendMode.Source:
            {
                colors.CopyTo(target);
                break;
            }

            case ImageBlendMode.SourceOver:
            {
                CoverageRows.Over(target, full, colors);
                break;
            }

            default:
            {
                Add(target, colors);
                break;
            }
        }
    }

    /// <summary>Adds colours to pixels, stopping each channel at its largest value.</summary>
    /// <param name="target">The pixels.</param>
    /// <param name="colors">The colours.</param>
    private static void Add(Span<byte> target, ReadOnlySpan<byte> colors)
    {
        var index = 0;
        for (; index <= target.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
        {
            Vector128.AddSaturate(Vector128.Create(target.Slice(index, Vector128<byte>.Count)), Vector128.Create(colors.Slice(index, Vector128<byte>.Count)))
                .CopyTo(target[index..]);
        }

        for (; index < target.Length; index++)
        {
            target[index] = (byte)Math.Min(byte.MaxValue, target[index] + colors[index]);
        }
    }
}
