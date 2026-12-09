// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Maps resolutions, subbands and clipped code-blocks into the coefficient plane (T.800 B.5–7).</summary>
internal static class Jpeg2000Subbands
{
    /// <summary>The number of detail subbands per decomposition.</summary>
    internal const int DetailBands = 3;

    /// <summary>The largest resolution group, with a table for each colour and opacity component.</summary>
    internal const int MaximumBandGroup = Jpeg2000Header.MaximumComponents * DetailBands;

    /// <summary>Finds the first subband number of a resolution in the component (T.800 Table B.1).</summary>
    /// <param name="resolution">The resolution from coarsest to finest.</param>
    /// <returns>The LL index or the first detail subband index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int FirstBand(int resolution) => resolution == 0 ? 0 : 1 + ((resolution - 1) * DetailBands);

    /// <summary>Locates the LL or detail rectangles at a tile resolution (T.800 B-15 and Table B.1).</summary>
    /// <param name="current">The bounds in the current resolution.</param>
    /// <param name="resolution">The zero-based resolution number from coarsest to finest.</param>
    /// <param name="quantization">The QCD payload.</param>
    /// <param name="blockSize">The effective code-block dimensions.</param>
    /// <param name="bands">The destination for the band layout records.</param>
    /// <returns>The number of band records written.</returns>
    internal static int Prepare(Jpeg2000Bounds current, int resolution, ReadOnlySpan<byte> quantization, ImageSize blockSize, Span<Jpeg2000TileBand> bands)
    {
        var size = current.Size;
        if (resolution == 0)
        {
            bands[0] = new(0, 0, size.Width, size.Height, Jpeg2000Tile.BandKind.Low, Jpeg2000Quantization.Read(quantization, 0), Inset(current.Left, current.Top, blockSize));
            return 1;
        }

        var lowBounds = current.Reduce(1);
        var low = lowBounds.Size;
        var highLeft = current.Left >> 1;
        var highTop = current.Top >> 1;
        var first = FirstBand(resolution);
        bands[0] = new(
            low.Width,
            0,
            size.Width - low.Width,
            low.Height,
            Jpeg2000Tile.BandKind.Horizontal,
            Jpeg2000Quantization.Read(quantization, first),
            Inset(highLeft, lowBounds.Top, blockSize));
        bands[1] = new(
            0,
            low.Height,
            low.Width,
            size.Height - low.Height,
            Jpeg2000Tile.BandKind.Vertical,
            Jpeg2000Quantization.Read(quantization, first + 1),
            Inset(lowBounds.Left, highTop, blockSize));
        bands[Jpeg2000Tile.DiagonalBandIndex] = new(
            low.Width,
            low.Height,
            size.Width - low.Width,
            size.Height - low.Height,
            Jpeg2000Tile.BandKind.Diagonal,
            Jpeg2000Quantization.Read(quantization, first + Jpeg2000Tile.DiagonalBandIndex),
            Inset(highLeft, highTop, blockSize));
        return DetailBands;
    }

    /// <summary>Prepares a shared band group or one group per component when QCC is used (T.800 A.6.5).</summary>
    /// <param name="current">The resolution bounds.</param>
    /// <param name="resolution">The zero-based resolution number.</param>
    /// <param name="quantization">The effective QCD and QCC settings.</param>
    /// <param name="blockSize">The effective code-block dimensions.</param>
    /// <param name="bands">Three records per quantizer group, including padding at resolution zero.</param>
    internal static void PrepareComponents(Jpeg2000Bounds current, int resolution, scoped in Jpeg2000QuantizationSet quantization, ImageSize blockSize, Span<Jpeg2000TileBand> bands)
    {
        var count = PrepareComponent(current, resolution, quantization, 0, blockSize, bands);
        var first = FirstBand(resolution);
        for (var start = DetailBands; start < bands.Length; start += DetailBands)
        {
            var component = start / DetailBands;
            var values = quantization.Get(component);
            var shift = quantization.GetShift(component);
            for (var band = 0; band < count; band++)
            {
                bands[start + band] = bands[band] with { Quantization = Jpeg2000Quantization.Read(values, first + band) with { RegionShift = shift } };
            }
        }
    }

    /// <summary>Builds the band rectangles and quantizers for one component's own sample grid.</summary>
    /// <param name="current">The component bounds at this resolution.</param>
    /// <param name="resolution">The zero-based resolution number.</param>
    /// <param name="quantization">The effective quantizers and region shifts.</param>
    /// <param name="component">The component index.</param>
    /// <param name="blockSize">The effective code-block dimensions.</param>
    /// <param name="bands">The subband descriptors to fill.</param>
    /// <returns>The number of active band descriptors.</returns>
    internal static int PrepareComponent(Jpeg2000Bounds current, int resolution, scoped in Jpeg2000QuantizationSet quantization, int component, ImageSize blockSize, Span<Jpeg2000TileBand> bands)
    {
        var count = Prepare(current, resolution, quantization.Get(component), blockSize, bands);
        var shift = quantization.GetShift(component);
        if (shift != 0)
        {
            for (var band = 0; band < count; band++)
            {
                bands[band] = bands[band] with { Quantization = bands[band].Quantization with { RegionShift = shift } };
            }
        }

        return count;
    }

    /// <summary>Selects the shared or component-specific subbands in one resolution group.</summary>
    /// <param name="group">The resolution's packed table of subbands.</param>
    /// <param name="resolution">The zero-based resolution number.</param>
    /// <param name="component">The component index in packet order.</param>
    /// <returns>The subbands without the padding at resolution zero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<Jpeg2000TileBand> SelectComponent(ReadOnlySpan<Jpeg2000TileBand> group, int resolution, int component) =>
        group.Slice(group.Length == DetailBands ? 0 : component * DetailBands, resolution == 0 ? 1 : DetailBands);

    /// <summary>Finds the code-block grid of one subband clipped to its precinct.</summary>
    /// <param name="band">The clipped subband rectangle.</param>
    /// <param name="size">The code-block dimensions before clipping.</param>
    /// <returns>The occupied code-block grid.</returns>
    internal static ImageSize Grid(in Jpeg2000TileBand band, ImageSize size) =>
        new(CountBlocks(band.Width, band.Inset.Width, size.Width), CountBlocks(band.Height, band.Inset.Height, size.Height));

    /// <summary>Finds the clipped vertical extent shared by all blocks in a row.</summary>
    /// <param name="band">The clipped subband.</param>
    /// <param name="row">The code-block row.</param>
    /// <param name="height">The code-block height before clipping.</param>
    /// <returns>The row's position and number of coefficient rows.</returns>
    internal static Jpeg2000SubbandsBlockRow Row(in Jpeg2000TileBand band, int row, int height)
    {
        var top = (row * height) - band.Inset.Height;
        var clippedTop = Math.Max(0, top);
        return new(band.Top + clippedTop, Math.Min(band.Height, top + height) - clippedTop);
    }

    /// <summary>Maps a clipped code-block into its parent coefficient plane.</summary>
    /// <param name="band">The clipped subband.</param>
    /// <param name="column">The code-block column.</param>
    /// <param name="row">The precomputed vertical extent.</param>
    /// <param name="width">The code-block width before clipping.</param>
    /// <returns>The clipped block, carrying its band's coding parameters.</returns>
    internal static Jpeg2000TileBand Block(in Jpeg2000TileBand band, int column, Jpeg2000SubbandsBlockRow row, int width)
    {
        var left = (column * width) - band.Inset.Width;
        var clippedLeft = Math.Max(0, left);
        return new(band.Left + clippedLeft, row.Top, Math.Min(band.Width, left + width) - clippedLeft, row.Height, band.Kind, band.Quantization, default);
    }

    /// <summary>Finds the horizontal and vertical offset of the first sample within its code-block.</summary>
    /// <param name="x">The absolute horizontal subband coordinate.</param>
    /// <param name="y">The absolute vertical subband coordinate.</param>
    /// <param name="size">The power-of-two block dimensions.</param>
    /// <returns>The offset from the first code-block origin.</returns>
    private static ImageSize Inset(uint x, uint y, ImageSize size) =>
        new((int)(x & (uint)(size.Width - 1)), (int)(y & (uint)(size.Height - 1)));

    /// <summary>Counts occupied blocks, including partial blocks at both edges.</summary>
    /// <param name="extent">The number of samples on the axis.</param>
    /// <param name="inset">The clipping at the start of the first block.</param>
    /// <param name="size">The block size in this axis.</param>
    /// <returns>The number of occupied blocks.</returns>
    private static int CountBlocks(int extent, int inset, int size) => extent == 0 ? 0 : ((extent + inset - 1) / size) + 1;
}
