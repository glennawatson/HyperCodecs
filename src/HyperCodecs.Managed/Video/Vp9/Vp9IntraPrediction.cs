// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>Implements the VP9 section 8.5.1 intra prediction modes for 4x4 transforms.</summary>
internal static class Vp9IntraPrediction
{
    /// <summary>DC mode index, used for unavailable neighbor modes.</summary>
    internal const int Average = 0;

    /// <summary>The vertical mode index.</summary>
    private const int Vertical = 1;

    /// <summary>The horizontal mode index.</summary>
    private const int Horizontal = 2;

    /// <summary>The 45-degree mode index.</summary>
    private const int DownLeft = 3;

    /// <summary>The 135-degree mode index.</summary>
    private const int DownRight = 4;

    /// <summary>The 117-degree mode index.</summary>
    private const int DownRightSteep = 5;

    /// <summary>The 153-degree mode index.</summary>
    private const int DownRightShallow = 6;

    /// <summary>The 207-degree mode index.</summary>
    private const int UpRightShallow = 7;

    /// <summary>The 63-degree mode index.</summary>
    private const int DownLeftSteep = 8;

    /// <summary>The true-motion mode index.</summary>
    private const int TrueMotion = 9;

    /// <summary>Samples per side of the transform.</summary>
    private const int Side = Vp9Tokens.Side;

    /// <summary>Top samples including the top-right extension.</summary>
    private const int TopCount = Side << 1;

    /// <summary>Top sample used on the first row.</summary>
    private const byte MissingTop = 127;

    /// <summary>Left sample used at the tile's left edge.</summary>
    private const byte MissingLeft = 129;

    /// <summary>DC predictor when neither edge is present.</summary>
    private const byte Center = 128;

    /// <summary>Shift to average a total weighted by four.</summary>
    private const int QuarterShift = 2;

    /// <summary>Fills a transform block from its reconstructed neighbors.</summary>
    /// <param name="plane">The padded reconstructed image plane.</param>
    /// <param name="stride">Samples per row.</param>
    /// <param name="x">The first sample column.</param>
    /// <param name="y">The first sample row.</param>
    /// <param name="edges">The available edges in the tile.</param>
    /// <param name="mode">The decoded intra mode.</param>
    internal static void Predict(Span<byte> plane, int stride, int x, int y, Vp9PredictionEdges edges, int mode)
    {
        Span<byte> top = stackalloc byte[TopCount];
        Span<byte> left = stackalloc byte[Side];
        var corner = ReadEdges(plane, stride, x, y, edges, top, left);
        var block = plane[((y * stride) + x)..];
        if (mode == Average)
        {
            FillAverage(block, stride, edges, top[..Side], left);
            return;
        }

        var samples = new Vp9IntraEdges(top, left, corner);
        for (var row = 0; row < Side; row++)
        {
            var line = block.Slice(row * stride, Side);
            for (var column = 0; column < Side; column++)
            {
                line[column] = Sample(samples, row, column, mode);
            }
        }
    }

    /// <summary>Reads the available predictor samples at the top, left and diagonal edges.</summary>
    /// <param name="plane">The padded reconstructed image plane.</param>
    /// <param name="stride">Samples per row.</param>
    /// <param name="x">The first sample column.</param>
    /// <param name="y">The first sample row.</param>
    /// <param name="edges">The available edges in the tile.</param>
    /// <param name="top">Receives the top and top-right samples.</param>
    /// <param name="left">Receives the left samples.</param>
    /// <returns>The top-left corner sample.</returns>
    private static byte ReadEdges(ReadOnlySpan<byte> plane, int stride, int x, int y, Vp9PredictionEdges edges, Span<byte> top, Span<byte> left)
    {
        var topRow = (y - 1) * stride;
        if (edges.Above)
        {
            var count = edges.ExtendTop ? Math.Min(TopCount, stride - x) : Side;
            plane.Slice(topRow + x, count).CopyTo(top);
            top[count..].Fill(top[count - 1]);
        }
        else
        {
            top.Fill(MissingTop);
        }

        for (var row = 0; row < Side; row++)
        {
            left[row] = edges.Left ? plane[((y + row) * stride) + x - 1] : MissingLeft;
        }

        if (!edges.Above)
        {
            return MissingTop;
        }

        return edges.Left ? plane[topRow + x - 1] : MissingLeft;
    }

    /// <summary>Fills a DC block with the average of its available edges.</summary>
    /// <param name="block">The plane starting at the transform block.</param>
    /// <param name="stride">Samples per row.</param>
    /// <param name="edges">The available edges in the tile.</param>
    /// <param name="top">The four top samples.</param>
    /// <param name="left">The four left samples.</param>
    private static void FillAverage(Span<byte> block, int stride, Vp9PredictionEdges edges, ReadOnlySpan<byte> top, ReadOnlySpan<byte> left)
    {
        var sum = 0;
        var count = 0;
        if (edges.Above)
        {
            sum += Sum(top);
            count += Side;
        }

        if (edges.Left)
        {
            sum += Sum(left);
            count += Side;
        }

        var averageSample = count == 0 ? Center : (byte)((sum + (count >> 1)) / count);
        for (var row = 0; row < Side; row++)
        {
            block.Slice(row * stride, Side).Fill(averageSample);
        }
    }

    /// <summary>Sums exactly four edge samples.</summary>
    /// <param name="edge">One predictor edge.</param>
    /// <returns>The integer sum.</returns>
    private static int Sum(ReadOnlySpan<byte> edge) => edge[0] + edge[1] + edge[Side - 1 - 1] + edge[Side - 1];

    /// <summary>Predicts one non-DC sample.</summary>
    /// <param name="edges">The reconstructed predictor samples.</param>
    /// <param name="row">The transform row.</param>
    /// <param name="column">The transform column.</param>
    /// <param name="mode">The intra mode.</param>
    /// <returns>The predicted sample.</returns>
    /// <exception cref="InvalidDataException">The mode is not a VP9 intra predictor.</exception>
    private static byte Sample(scoped Vp9IntraEdges edges, int row, int column, int mode) => mode switch
    {
        Vertical => edges.Top[column],
        Horizontal => edges.Left[row],
        DownLeft => Diagonal(edges.Top, row + column),
        DownRight => Average3(edges.At(column - row - 1 - 1), edges.At(column - row - 1), edges.At(column - row)),
        DownRightSteep => DiagonalSteep(edges, distance: row, offset: column),
        DownRightShallow => DiagonalSteep(new(edges.Left, edges.Top, edges.Corner), distance: column, offset: row),
        UpRightShallow => Shallow(edges.Left, row, column, Side - 1),
        DownLeftSteep => Shallow(edges.Top, column, row, TopCount - 1),
        TrueMotion => (byte)Math.Clamp(edges.Top[column] + edges.Left[row] - edges.Corner, 0, byte.MaxValue),
        _ => throw new InvalidDataException("Invalid VP9 prediction mode."),
    };

    /// <summary>Predicts along the 45-degree diagonal from the top row.</summary>
    /// <param name="top">The available top samples including the extension.</param>
    /// <param name="offset">The unweighted diagonal coordinate.</param>
    /// <returns>The diagonally predicted sample.</returns>
    private static byte Diagonal(ReadOnlySpan<byte> top, int offset) =>
        offset + 1 + 1 < top.Length ? Average3(top[offset], top[offset + 1], top[offset + 1 + 1]) : top[^1];

    /// <summary>Predicts a fractional diagonal using the appropriate two- or three-sample kernel.</summary>
    /// <param name="edge">The source edge.</param>
    /// <param name="offset">The location along the edge.</param>
    /// <param name="distance">The distance from the edge, which determines the fractional phase.</param>
    /// <param name="last">The last edge index to extend.</param>
    /// <returns>The predicted sample.</returns>
    private static byte Shallow(ReadOnlySpan<byte> edge, int offset, int distance, int last)
    {
        var start = offset + (distance >> 1);
        var firstSample = edge[Math.Min(start, last)];
        var secondSample = edge[Math.Min(start + 1, last)];
        return (distance & 1) == 0 ? Average2(firstSample, secondSample) : Average3(firstSample, secondSample, edge[Math.Min(start + 1 + 1, last)]);
    }

    /// <summary>Predicts the 117-degree direction or its transpose.</summary>
    /// <param name="edges">The predictor for the requested orientation.</param>
    /// <param name="distance">The distance from the predictor edge.</param>
    /// <param name="offset">The position parallel to that edge.</param>
    /// <returns>The predicted sample.</returns>
    private static byte DiagonalSteep(scoped Vp9IntraEdges edges, int distance, int offset)
    {
        var top = offset - (distance >> 1);
        if (top < 0)
        {
            var left = (offset << 1) - distance;
            return Average3(edges.At(left + 1), edges.At(left), edges.At(left - 1));
        }

        return (distance & 1) == 0
            ? Average2(edges.At(top - 1), edges.At(top))
            : Average3(edges.At(top - 1 - 1), edges.At(top - 1), edges.At(top));
    }

    /// <summary>Averages two neighboring edge samples.</summary>
    /// <param name="firstSample">The first sample.</param>
    /// <param name="secondSample">The second sample.</param>
    /// <returns>The rounded average.</returns>
    private static byte Average2(int firstSample, int secondSample) => (byte)((firstSample + secondSample + 1) >> 1);

    /// <summary>Averages three neighboring edge samples, giving the middle sample twice the weight.</summary>
    /// <param name="firstSample">The first sample.</param>
    /// <param name="middleSample">The center sample.</param>
    /// <param name="lastSample">The third sample.</param>
    /// <returns>The rounded weighted average.</returns>
    private static byte Average3(int firstSample, int middleSample, int lastSample) => (byte)((firstSample + (middleSample << 1) + lastSample + (1 << 1)) >> QuarterShift);

    /// <summary>Presents top and left predictor samples as a signed sequence around the corner.</summary>
    /// <param name="top">The top samples.</param>
    /// <param name="left">The left samples.</param>
    /// <param name="corner">The diagonal corner sample.</param>
    private readonly ref struct Vp9IntraEdges(ReadOnlySpan<byte> top, ReadOnlySpan<byte> left, byte corner)
    {
        /// <summary>Gets the top predictor samples.</summary>
        internal ReadOnlySpan<byte> Top { get; } = top;

        /// <summary>Gets the left predictor samples.</summary>
        internal ReadOnlySpan<byte> Left { get; } = left;

        /// <summary>Gets the diagonal corner sample.</summary>
        internal byte Corner { get; } = corner;

        /// <summary>Reads a predictor relative to the start of the top row.</summary>
        /// <param name="index">The top index, or a negative index into the corner and left column.</param>
        /// <returns>The sample at that coordinate.</returns>
        internal byte At(int index)
        {
            if (index >= 0)
            {
                return Top[index];
            }

            return index == -1 ? Corner : Left[-index - 1 - 1];
        }
    }
}
