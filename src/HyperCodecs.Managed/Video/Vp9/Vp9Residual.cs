// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>Predicts and reconstructs the VP9 section 6.4.21 lossless residual planes.</summary>
internal static class Vp9Residual
{
    /// <summary>The number of coded YCbCr planes.</summary>
    private const int Planes = 3;

    /// <summary>The side of a lossless transform in samples.</summary>
    private const int Side = Vp9Tokens.Side;

    /// <summary>Reconstructs each plane of a coded block.</summary>
    /// <param name="reader">The tile entropy stream.</param>
    /// <param name="context">The tile reconstruction state.</param>
    /// <param name="block">The nominal mode-info rectangle.</param>
    /// <param name="modes">The four luma modes in the first mode-info cell.</param>
    /// <param name="chroma">The mode of both chroma planes.</param>
    /// <param name="skip">Whether the block has no coded transform coefficients.</param>
    internal static void Decode(
        scoped ref Vp9BoolReader reader,
        scoped Vp9TileContext context,
        Vp9Block block,
        scoped ReadOnlySpan<byte> modes,
        byte chroma,
        bool skip)
    {
        var picture = context.Picture;
        for (var plane = 0; plane < Planes; plane++)
        {
            var horizontal = plane == 0 ? 1 : 1 - picture.HorizontalChromaShift;
            var vertical = plane == 0 ? 1 : 1 - picture.VerticalChromaShift;
            var layout = Layout(block, context, horizontal, vertical);
            var model = plane == 0 ? context.Coefficients[..Vp9ProbabilityHeader.CoefficientsPerPlane] : context.Coefficients[Vp9ProbabilityHeader.CoefficientsPerPlane..];
            var work = new PlaneWork(picture.Plane(plane), picture.Above.Nonzero(plane, horizontal), picture.Left.Nonzero(plane, vertical), model);
            DecodePlane(ref reader, layout, work, plane == 0 ? modes : [], chroma, skip);
        }
    }

    /// <summary>Sizes the prediction block and plane in units of 4x4 transforms.</summary>
    /// <param name="block">The block in mode-info cells.</param>
    /// <param name="context">The tile reconstruction state.</param>
    /// <param name="horizontal">The log base 2 of horizontal transforms per mode-info cell.</param>
    /// <param name="vertical">The log base 2 of vertical transforms per mode-info cell.</param>
    /// <returns>The plane geometry and transform bounds.</returns>
    private static Vp9PlaneBlock Layout(Vp9Block block, scoped Vp9TileContext context, int horizontal, int vertical)
    {
        var (row, column, width, height) = block;
        var rectangle = new Vp9Block(row << vertical, column << horizontal, width << horizontal, height << vertical);
        var planeColumns = context.Picture.Columns << horizontal;
        return new(rectangle, planeColumns * Side, planeColumns, context.Picture.Rows << vertical, context.StartColumn << horizontal, (Vp9Picture.SuperblockSide << vertical) - 1);
    }

    /// <summary>Reconstructs a plane block in transform raster order.</summary>
    /// <param name="reader">The tile entropy stream.</param>
    /// <param name="layout">The plane and block geometry.</param>
    /// <param name="work">The plane storage and coefficient model.</param>
    /// <param name="modes">The luma modes, or empty for chroma.</param>
    /// <param name="chroma">The chroma mode.</param>
    /// <param name="skip">Whether to skip the residual stream.</param>
    private static void DecodePlane(
        scoped ref Vp9BoolReader reader,
        in Vp9PlaneBlock layout,
        scoped PlaneWork work,
        scoped ReadOnlySpan<byte> modes,
        byte chroma,
        bool skip)
    {
        var (block, stride, width, height, tileStart, mask) = layout;
        var subModes = !modes.IsEmpty && block.Width == 1 << 1 && block.Height == 1 << 1;
        var singleMode = modes.IsEmpty ? chroma : modes[0];
        var endX = Math.Min(block.Column + block.Width, width);
        var endY = Math.Min(block.Row + block.Height, height);
        Span<int> values = stackalloc int[Vp9Tokens.Count];
        for (var y = block.Row; y < endY; y++)
        {
            var sideIndex = y & mask;
            for (var x = block.Column; x < endX; x++)
            {
                var mode = subModes ? modes[((y - block.Row) << 1) + x - block.Column] : singleMode;
                var edges = new Vp9PredictionEdges(y != 0, x != tileStart, x + 1 < block.Column + block.Width);
                Vp9IntraPrediction.Predict(work.Pixels, stride, x * Side, y * Side, edges, mode);
                var initialContext = work.Above[x] + work.Left[sideIndex];
                var nonzero = !skip && Vp9Tokens.Read(ref reader, work.Model, initialContext, values);
                if (nonzero)
                {
                    Vp9LosslessTransform.Add(values, work.Pixels[(((y * stride) + x) * Side)..], stride);
                }

                var flag = nonzero ? (byte)1 : (byte)0;
                work.Above[x] = flag;
                work.Left[sideIndex] = flag;
            }
        }
    }

    /// <summary>Views the target samples, edge flags and model for one plane.</summary>
    /// <param name="pixels">The padded plane samples.</param>
    /// <param name="above">The nonzero flags above the block.</param>
    /// <param name="left">The nonzero flags to the left.</param>
    /// <param name="model">The coefficient model for this plane type.</param>
    private readonly ref struct PlaneWork(Span<byte> pixels, Span<byte> above, Span<byte> left, ReadOnlySpan<byte> model)
    {
        /// <summary>Gets the padded plane samples.</summary>
        internal Span<byte> Pixels { get; } = pixels;

        /// <summary>Gets the nonzero flags above the block.</summary>
        internal Span<byte> Above { get; } = above;

        /// <summary>Gets the nonzero flags to the left.</summary>
        internal Span<byte> Left { get; } = left;

        /// <summary>Gets the coefficient model for this plane type.</summary>
        internal ReadOnlySpan<byte> Model { get; } = model;
    }
}
