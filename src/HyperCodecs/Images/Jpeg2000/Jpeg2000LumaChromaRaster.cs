// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes sYCC and e-sYCC presentations to straight RGBA.</summary>
internal static class Jpeg2000LumaChromaRaster
{
    /// <summary>Writes colour and alpha into the final raster without staging a second row.</summary>
    /// <param name="rows">The decoded native image.</param>
    /// <param name="channels">The source channel roles and opacity mode.</param>
    /// <param name="destination">The exact RGBA raster.</param>
    /// <param name="token">Cancels writing.</param>
    internal static void Write(Jpeg2000SampleRows rows, Jp2Channels channels, Span<byte> destination, CancellationToken token)
    {
        var rowBytes = rows.Size.Width * ImageSize.PixelBytes;
        for (var y = 0; y < rows.Size.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            var target = destination.Slice(y * rowBytes, rowBytes);
            var alpha = channels.Opacity == 0 ? default : rows.GetChannel(channels.Opacity - 1, y);
            var source = new Jpeg2000LumaChromaRowsSources(rows.GetChannel(channels.Red, y), rows.GetChannel(channels.Green, y), rows.GetChannel(channels.Blue, y), alpha);
            Jpeg2000LumaChromaRows.Write(source, channels.ColorSpace, target, ImageSize.PixelBytes, channels.Premultiplied, token);
            if (channels.Opacity != 0)
            {
                Jpeg2000RowWriter.WriteSingle(alpha, target[PackedRedGreenBlueSamples.PixelBytes..], ImageSize.PixelBytes, token);
            }
        }
    }
}
