// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Projects resolution precincts onto packed subband rectangles (T.800 B.6 and B.7).</summary>
internal static class Jpeg2000PrecinctBands
{
    /// <summary>Clips a tile's subbands to a precinct while retaining their coefficient-plane offsets.</summary>
    /// <param name="resolution">The tile's absolute resolution bounds.</param>
    /// <param name="precinct">The clipped precinct in that resolution.</param>
    /// <param name="bands">The full subband rectangles in packet order.</param>
    /// <param name="blockSize">The effective code-block dimensions for this resolution.</param>
    /// <param name="destination">The output subband rectangles in packet order.</param>
    internal static void Clip(
        Jpeg2000Bounds resolution,
        Jpeg2000Bounds precinct,
        ReadOnlySpan<Jpeg2000TileBand> bands,
        ImageSize blockSize,
        Span<Jpeg2000TileBand> destination)
    {
        if (bands.Length == 1)
        {
            destination[0] = ClipBand(bands[0], precinct.Left - resolution.Left, precinct.Top - resolution.Top, precinct.Size, blockSize);
            return;
        }

        // Even-indexed samples map to the low-pass band, and odd-indexed samples map to the high-pass band.
        var tileLow = resolution.Reduce(1);
        var low = precinct.Reduce(1);
        var lowX = low.Left - tileLow.Left;
        var lowY = low.Top - tileLow.Top;
        var highX = (precinct.Left >> 1) - (resolution.Left >> 1);
        var highY = (precinct.Top >> 1) - (resolution.Top >> 1);
        var lowSize = low.Size;
        var size = precinct.Size;
        var highWidth = size.Width - lowSize.Width;
        var highHeight = size.Height - lowSize.Height;
        destination[0] = ClipBand(bands[0], highX, lowY, new(highWidth, lowSize.Height), blockSize);
        destination[1] = ClipBand(bands[1], lowX, highY, new(lowSize.Width, highHeight), blockSize);
        destination[Jpeg2000Tile.DiagonalBandIndex] = ClipBand(bands[Jpeg2000Tile.DiagonalBandIndex], highX, highY, new(highWidth, highHeight), blockSize);
    }

    /// <summary>Places a precinct's subband in the plane and shifts the first code-block inset.</summary>
    /// <param name="band">The full subband rectangle.</param>
    /// <param name="x">The horizontal offset in subband samples.</param>
    /// <param name="y">The vertical offset in subband samples.</param>
    /// <param name="size">The clipped subband dimensions.</param>
    /// <param name="blockSize">The effective code-block dimensions.</param>
    /// <returns>The subband rectangle participating in the packet.</returns>
    private static Jpeg2000TileBand ClipBand(in Jpeg2000TileBand band, uint x, uint y, ImageSize size, ImageSize blockSize) =>
        band with
        {
            Left = band.Left + (int)x,
            Top = band.Top + (int)y,
            Width = size.Width,
            Height = size.Height,
            Inset = new((band.Inset.Width + (int)x) & (blockSize.Width - 1), (band.Inset.Height + (int)y) & (blockSize.Height - 1)),
        };
}
