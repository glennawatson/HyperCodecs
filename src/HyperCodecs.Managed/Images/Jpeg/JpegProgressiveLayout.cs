// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Describes the progressive coefficient pages in interleaved minimum coded unit order.</summary>
/// <param name="Columns">The number of interleaved minimum coded units in one row.</param>
/// <param name="Rows">The number of interleaved minimum coded unit rows.</param>
/// <param name="UnitSamples">The number of coefficients per interleaved minimum coded unit.</param>
/// <param name="RowsPerPage">The maximum number of complete minimum coded unit rows in one page.</param>
internal readonly record struct JpegProgressiveLayout(int Columns, int Rows, int UnitSamples, int RowsPerPage)
{
    /// <summary>The usual maximum page size, counted in 16-bit coefficients.</summary>
    private const int TargetPageSamples = 1 << 23;

    /// <summary>Gets the length of one interleaved row in coefficients.</summary>
    internal int RowSamples => Columns * UnitSamples;

    /// <summary>Gets the number of pages needed to cover the frame.</summary>
    internal int PageCount => DivideUp(Rows, RowsPerPage);

    /// <summary>Builds the minimum coded unit geometry of the interleaved scan (T.81 A.2.3).</summary>
    /// <param name="size">The original image dimensions.</param>
    /// <param name="sampling">The frame's component sampling factors.</param>
    /// <returns>The buffer layout.</returns>
    internal static JpegProgressiveLayout Create(ImageSize size, JpegEncoderSampling sampling)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        var columns = DivideUp(size.Width, sampling.Horizontal * Side);
        var rows = DivideUp(size.Height, sampling.Vertical * Side);
        var unitSamples = 0;
        for (var component = 0; component < sampling.Components; component++)
        {
            unitSamples += Component(size, sampling, component, unitSamples).UnitSamples;
        }

        return new(columns, rows, unitSamples, Math.Max(1, TargetPageSamples / (columns * unitSamples)));
    }

    /// <summary>Gets the actual non-interleaved grid, excluding dummy blocks at the edges (T.81 A.2.2).</summary>
    /// <param name="size">The image dimensions before padding.</param>
    /// <param name="sampling">The sampling factors of the frame.</param>
    /// <param name="component">The component's frame index.</param>
    /// <param name="offset">Its coefficient offset within the interleaved minimum coded unit.</param>
    /// <returns>The component scan geometry.</returns>
    internal static JpegProgressiveComponent Component(ImageSize size, JpegEncoderSampling sampling, int component, int offset)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        var pair = sampling.TablePair(component);
        var horizontal = pair == 0 ? sampling.Horizontal : 1;
        var vertical = pair == 0 ? sampling.Vertical : 1;
        var columns = DivideUp(size.Width * horizontal, sampling.Horizontal * Side);
        var rows = DivideUp(size.Height * vertical, sampling.Vertical * Side);
        return new(columns, rows, horizontal, vertical, offset, pair);
    }

    /// <summary>Gets the coefficient count of a single page, accounting for the final partial page.</summary>
    /// <param name="page">The zero-based page index.</param>
    /// <returns>The required coefficient count, excluding pool padding.</returns>
    internal int PageSamples(int page) => RowSamples * Math.Min(RowsPerPage, Rows - (page * RowsPerPage));

    /// <summary>Rounds a strictly positive quotient up to a whole number.</summary>
    /// <param name="value">The item count.</param>
    /// <param name="divisor">The group size.</param>
    /// <returns>The number of groups.</returns>
    private static int DivideUp(int value, int divisor) => ((value - 1) / divisor) + 1;
}
