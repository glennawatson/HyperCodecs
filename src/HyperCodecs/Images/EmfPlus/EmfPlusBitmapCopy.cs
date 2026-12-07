// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Copies or scales a whole top-down ARGB32 raster to a separate RGBA8 viewport.</summary>
internal static class EmfPlusBitmapCopy
{
    /// <summary>The largest row segment copied between cancellation checks.</summary>
    private const int ChunkPixels = 4096;

    /// <summary>The factor that expresses pixel centers as an integer half-pixel count.</summary>
    private const int HalfPixelFactor = 2;

    /// <summary>Copies source color and alpha over the full destination with nearest-neighbor sampling.</summary>
    /// <param name="source">The tightly packed top-down BGRA bitmap.</param>
    /// <param name="bitmap">The source bitmap size.</param>
    /// <param name="output">The destination RGBA bytes.</param>
    /// <param name="viewport">The destination size.</param>
    /// <param name="cancellationToken">Cancels between bounded copy segments.</param>
    internal static void Copy(ReadOnlySpan<byte> source, ImageSize bitmap, Span<byte> output, ImageSize viewport, CancellationToken cancellationToken)
    {
        if (bitmap == viewport)
        {
            CopySameSize(source, output, cancellationToken);
            return;
        }

        var sourceStride = bitmap.Width * ImageSize.PixelBytes;
        var targetStride = viewport.Width * ImageSize.PixelBytes;
        for (var y = 0; y < viewport.Height; y++)
        {
            var sourceY = SampleCoordinate(y, bitmap.Height, viewport.Height);
            var row = source.Slice(sourceY * sourceStride, sourceStride);
            ScaleRow(row, bitmap.Width, output.Slice(y * targetStride, targetStride), viewport.Width, cancellationToken);
        }
    }

    /// <summary>Copies without sampling when the viewport is the same size as the bitmap.</summary>
    /// <param name="source">The packed BGRA pixels.</param>
    /// <param name="output">The separate RGBA destination.</param>
    /// <param name="cancellationToken">Cancels between copy segments.</param>
    private static void CopySameSize(ReadOnlySpan<byte> source, Span<byte> output, CancellationToken cancellationToken)
    {
        const int chunkBytes = ChunkPixels * ImageSize.PixelBytes;
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(source.Length, chunkBytes);
            EmfPlusPixelOrder.SwapRedBlue(source[..count], output[..count]);
            source = source[count..];
            output = output[count..];
        }
    }

    /// <summary>Resamples one row by selecting the input pixel containing each output center.</summary>
    /// <param name="source">The bitmap row in BGRA order.</param>
    /// <param name="width">The width of the bitmap.</param>
    /// <param name="output">The viewport row in RGBA order.</param>
    /// <param name="viewportWidth">The width of the viewport.</param>
    /// <param name="cancellationToken">Cancels between pixel segments.</param>
    private static void ScaleRow(ReadOnlySpan<byte> source, int width, Span<byte> output, int viewportWidth, CancellationToken cancellationToken)
    {
        for (var start = 0; start < viewportWidth; start += ChunkPixels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = Math.Min(start + ChunkPixels, viewportWidth);
            for (var x = start; x < end; x++)
            {
                var sourceOffset = SampleCoordinate(x, width, viewportWidth) * ImageSize.PixelBytes;
                EmfPlusPixelOrder.SwapPixel(source, sourceOffset, output, x * ImageSize.PixelBytes);
            }
        }
    }

    /// <summary>Maps a half-integer output pixel center into a valid input pixel index.</summary>
    /// <param name="index">The output pixel index.</param>
    /// <param name="sourceSize">The source width or height.</param>
    /// <param name="outputSize">The corresponding viewport extent.</param>
    /// <returns>The nearest input sample index.</returns>
    private static int SampleCoordinate(int index, int sourceSize, int outputSize) =>
        (int)(((((long)index * HalfPixelFactor) + 1) * sourceSize) / ((long)outputSize * HalfPixelFactor));
}
