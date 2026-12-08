// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Places TIFF Section 21 sample units or separate planes in global page coordinates.</summary>
internal static class TiffLumaChromaSamples
{
    /// <summary>The offset of blue chroma when staging components in red-green-blue-alpha order.</summary>
    private const int ChromaBlueChannel = 1;

    /// <summary>The offset of red chroma when staging components in red-green-blue-alpha order.</summary>
    private const int ChromaRedChannel = 2;

    /// <summary>Writes the visible part of one separate plane segment.</summary>
    /// <param name="data">The decoded segment bytes.</param>
    /// <param name="stride">The stored width of each component row.</param>
    /// <param name="rectangle">The visible segment position in luma pixels.</param>
    /// <param name="raster">The luma and chroma destinations.</param>
    /// <param name="plane">Zero for luma, one for blue chroma, or two for red chroma.</param>
    /// <param name="token">Cancels between rows.</param>
    internal static void WritePlane(
        ReadOnlySpan<byte> data,
        int stride,
        TiffSegmentRectangle rectangle,
        scoped TiffLumaChromaRaster raster,
        int plane,
        CancellationToken token)
    {
        if (plane == 0 || raster.FullChroma)
        {
            for (var row = 0; row < rectangle.Height; row++)
            {
                token.ThrowIfCancellationRequested();
                var position = (((rectangle.Y + row) * raster.Size.Width) + rectangle.X) * ImageSize.PixelBytes;
                WriteChannel(data.Slice(row * stride, rectangle.Width), raster.Pixels[(position + plane)..]);
            }

            return;
        }

        var sampling = raster.Format.Sampling;
        var width = TiffLumaChromaFormat.ChromaLength(rectangle.Width, sampling.Width);
        var height = TiffLumaChromaFormat.ChromaLength(rectangle.Height, sampling.Height);
        var start = ((rectangle.Y / sampling.Height) * raster.ChromaSize.Width) + (rectangle.X / sampling.Width);
        var chroma = plane == ChromaBlueChannel ? raster.ChromaBlue : raster.ChromaRed;
        for (var row = 0; row < height; row++)
        {
            token.ThrowIfCancellationRequested();
            data.Slice(row * stride, width).CopyTo(chroma[(start + (row * raster.ChromaSize.Width))..]);
        }
    }

    /// <summary>Writes the interleaved luma blocks followed by each unit's blue chroma and red chroma.</summary>
    /// <param name="data">The decoded segment bytes.</param>
    /// <param name="stride">The stored number of chroma units in a row.</param>
    /// <param name="rectangle">The visible segment extent in luma pixels.</param>
    /// <param name="raster">The luma and chroma destinations.</param>
    /// <param name="token">Cancels between groups of rows.</param>
    internal static void WriteUnits(
        ReadOnlySpan<byte> data,
        int stride,
        TiffSegmentRectangle rectangle,
        scoped TiffLumaChromaRaster raster,
        CancellationToken token)
    {
        var sampling = raster.Format.Sampling;
        if (raster.FullChroma)
        {
            WriteFullUnits(data, stride, rectangle, raster, token);
            return;
        }

        var lumaCount = sampling.Width * sampling.Height;
        var unitBytes = lumaCount + ChromaRedChannel;
        var width = TiffLumaChromaFormat.ChromaLength(rectangle.Width, sampling.Width);
        var height = TiffLumaChromaFormat.ChromaLength(rectangle.Height, sampling.Height);
        var start = ((rectangle.Y / sampling.Height) * raster.ChromaSize.Width) + (rectangle.X / sampling.Width);
        for (var row = 0; row < height; row++)
        {
            token.ThrowIfCancellationRequested();
            var chroma = start + (row * raster.ChromaSize.Width);
            var units = data.Slice(row * stride * unitBytes, width * unitBytes);
            var imageY = row * sampling.Height;
            for (var column = 0; column < width; column++)
            {
                var unit = units.Slice(column * unitBytes, unitBytes);
                var imageX = column * sampling.Width;
                var visible = new ImageSize(Math.Min(sampling.Width, rectangle.Width - imageX), Math.Min(sampling.Height, rectangle.Height - imageY));
                var pixel = (((rectangle.Y + imageY) * raster.Size.Width) + rectangle.X + imageX) * ImageSize.PixelBytes;
                WriteLumaUnit(unit, raster.Pixels[pixel..], raster.Size.Width * ImageSize.PixelBytes, visible, sampling.Width);
                raster.ChromaBlue[chroma + column] = unit[lumaCount];
                raster.ChromaRed[chroma + column] = unit[lumaCount + 1];
            }
        }
    }

    /// <summary>Converts full-resolution interleaved samples directly into the destination.</summary>
    /// <param name="data">The decoded segment bytes.</param>
    /// <param name="stride">The stored width of the segment.</param>
    /// <param name="rectangle">The visible segment extent.</param>
    /// <param name="raster">The packed page destination.</param>
    /// <param name="token">Cancels between rows.</param>
    private static void WriteFullUnits(ReadOnlySpan<byte> data, int stride, TiffSegmentRectangle rectangle, scoped TiffLumaChromaRaster raster, CancellationToken token)
    {
        var matrix = raster.Format.Matrix;
        var sourceBytes = rectangle.Width * TiffRedGreenBlue8.Components;
        var outputBytes = rectangle.Width * ImageSize.PixelBytes;
        for (var row = 0; row < rectangle.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            var pixels = data.Slice(row * stride * TiffRedGreenBlue8.Components, sourceBytes);
            var position = (((rectangle.Y + row) * raster.Size.Width) + rectangle.X) * ImageSize.PixelBytes;
            TiffLumaChromaPackedRedGreenBlue.ConvertRow(pixels, raster.Pixels.Slice(position, outputBytes), matrix);
        }
    }

    /// <summary>Writes the visible luma rectangle within one interleaved sample unit.</summary>
    /// <param name="unit">The complete encoded set of luma and chroma values.</param>
    /// <param name="output">The first pixel of the unit in the staging plane.</param>
    /// <param name="stride">The stride of the output page in bytes.</param>
    /// <param name="visible">The number of visible columns and rows in the unit.</param>
    /// <param name="storedWidth">The number of luma values in each stored row.</param>
    private static void WriteLumaUnit(ReadOnlySpan<byte> unit, Span<byte> output, int stride, ImageSize visible, int storedWidth)
    {
        for (var row = 0; row < visible.Height; row++)
        {
            WriteChannel(unit.Slice(row * storedWidth, visible.Width), output[(row * stride)..]);
        }
    }

    /// <summary>Scatters one component into consecutive staging pixels.</summary>
    /// <param name="input">The samples to place.</param>
    /// <param name="output">The first sample's byte in the output.</param>
    private static void WriteChannel(ReadOnlySpan<byte> input, Span<byte> output)
    {
        for (var index = 0; index < input.Length; index++)
        {
            output[index * ImageSize.PixelBytes] = input[index];
        }
    }
}
