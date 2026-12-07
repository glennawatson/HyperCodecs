// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.IffIlbm;

/// <summary>Makes only the transparent-color pixels linked to the image border transparent.</summary>
internal static class IlbmLasso
{
    /// <summary>The temporary alpha marker for a pixel matching the background color.</summary>
    internal const byte Candidate = 1;

    /// <summary>The alpha byte's position in an RGBA pixel.</summary>
    private const int AlphaOffset = ImageSize.PixelBytes - 1;

    /// <summary>Flood-fills candidates from the border and restores opaque interior candidates.</summary>
    /// <param name="pixels">Packed RGBA pixels with marked background-color candidates.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="cancellationToken">Cancels the fill.</param>
    internal static void Apply(Span<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        var queue = ArrayPool<int>.Shared.Rent(pixels.Length / ImageSize.PixelBytes);
        try
        {
            var tail = EnqueueBorder(pixels, size, queue, cancellationToken);
            Expand(pixels, size.Width, queue, tail, cancellationToken);
            RestoreInterior(pixels, size, cancellationToken);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(queue);
        }
    }

    /// <summary>Starts the fill at every candidate touching an image edge.</summary>
    /// <param name="pixels">Packed RGBA pixels with candidate markers.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="queue">The fill queue.</param>
    /// <param name="cancellationToken">Cancels scanning the edge pixels.</param>
    /// <returns>The count of candidates queued.</returns>
    private static int EnqueueBorder(Span<byte> pixels, ImageSize size, Span<int> queue, CancellationToken cancellationToken)
    {
        var tail = 0;
        var width = size.Width;
        var bottom = (size.Height - 1) * width;
        for (var x = 0; x < width; x++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Enqueue(pixels, x, queue, ref tail);
            Enqueue(pixels, bottom + x, queue, ref tail);
        }

        for (var start = width; start < bottom; start += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Enqueue(pixels, start, queue, ref tail);
            Enqueue(pixels, start + width - 1, queue, ref tail);
        }

        return tail;
    }

    /// <summary>Visits every candidate connected by a horizontal or vertical neighbor.</summary>
    /// <param name="pixels">Packed RGBA pixels with candidate markers.</param>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="queue">The fill queue.</param>
    /// <param name="tail">The initial number of border candidates.</param>
    /// <param name="cancellationToken">Cancels flood filling.</param>
    private static void Expand(Span<byte> pixels, int width, Span<int> queue, int tail, CancellationToken cancellationToken)
    {
        var count = pixels.Length / ImageSize.PixelBytes;
        for (var head = 0; head < tail; head++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pixel = queue[head];
            var x = pixel % width;
            if (x > 0)
            {
                Enqueue(pixels, pixel - 1, queue, ref tail);
            }

            if (x < width - 1)
            {
                Enqueue(pixels, pixel + 1, queue, ref tail);
            }

            if (pixel >= width)
            {
                Enqueue(pixels, pixel - width, queue, ref tail);
            }

            if (pixel < count - width)
            {
                Enqueue(pixels, pixel + width, queue, ref tail);
            }
        }
    }

    /// <summary>Marks a candidate transparent before queuing it so each pixel is visited at most once.</summary>
    /// <param name="pixels">Packed RGBA pixels with candidate markers.</param>
    /// <param name="pixel">The index of the pixel to visit.</param>
    /// <param name="queue">The fill queue.</param>
    /// <param name="tail">The next free entry in the queue.</param>
    private static void Enqueue(Span<byte> pixels, int pixel, Span<int> queue, ref int tail)
    {
        ref var alpha = ref pixels[(pixel * ImageSize.PixelBytes) + AlphaOffset];
        if (alpha != Candidate)
        {
            return;
        }

        alpha = 0;
        queue[tail] = pixel;
        tail++;
    }

    /// <summary>Makes candidates not reached by the fill fully opaque.</summary>
    /// <param name="pixels">Packed RGBA pixels after the fill.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="cancellationToken">Cancels processing of the rows.</param>
    private static void RestoreInterior(Span<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        var stride = size.Width * ImageSize.PixelBytes;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var alpha = AlphaOffset; alpha < stride; alpha += ImageSize.PixelBytes)
            {
                if (pixels[alpha] == Candidate)
                {
                    pixels[alpha] = byte.MaxValue;
                }
            }

            pixels = pixels[stride..];
        }
    }
}
