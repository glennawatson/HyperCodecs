// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Reconstructs test samples using the scalar equations in SMPTE RDD 36 §§7.2–7.5.</summary>
internal static class ProResTestInverseDiscreteCosineTransform
{
    /// <summary>The number of columns and rows per block.</summary>
    private const int BlockSide = 8;

    /// <summary>The number of frequencies in a complete block.</summary>
    private const int BlockValues = BlockSide * BlockSide;

    /// <summary>The vertical blocks in one macroblock of either component type.</summary>
    private const int BlockRows = 2;

    /// <summary>The ten-bit midpoint restored after the inverse transform.</summary>
    private const int SampleCenter = 512;

    /// <summary>The maximum ten-bit output sample.</summary>
    private const int SampleMaximum = 1_023;

    /// <summary>Half the transform normalization factor on one axis.</summary>
    private const double BasisScale = 0.5;

    /// <summary>Normalized cosine weights, indexed by spatial position and then frequency.</summary>
    private static readonly double[] Basis = CreateBasis();

    /// <summary>Gets the progressive scan coordinates from Figure 4.</summary>
    private static ReadOnlySpan<byte> ScannedFrequency =>
    [
        0x00, 0x01, 0x04, 0x05, 0x10, 0x11, 0x15, 0x16,
        0x02, 0x03, 0x06, 0x07, 0x12, 0x14, 0x17, 0x1C,
        0x08, 0x09, 0x0C, 0x0D, 0x13, 0x18, 0x1B, 0x1D,
        0x0A, 0x0B, 0x0E, 0x0F, 0x19, 0x1A, 0x1E, 0x1F,
        0x20, 0x21, 0x25, 0x26, 0x2D, 0x2E, 0x35, 0x36,
        0x22, 0x24, 0x27, 0x2C, 0x2F, 0x34, 0x37, 0x3C,
        0x23, 0x28, 0x2B, 0x30, 0x33, 0x38, 0x3B, 0x3D,
        0x29, 0x2A, 0x31, 0x32, 0x39, 0x3A, 0x3E, 0x3F,
    ];

    /// <summary>Decodes a component and places all of its displayed blocks.</summary>
    /// <param name="encoded">The byte-aligned component coefficient stream.</param>
    /// <param name="slice">Its position, extent and quantization.</param>
    /// <param name="blockColumns">The number of blocks per macroblock row.</param>
    /// <param name="stride">The width of the displayed plane in samples.</param>
    /// <param name="pixels">The complete reconstructed plane.</param>
    internal static void Render(ReadOnlySpan<byte> encoded, ProResTestSlice slice, int blockColumns, int stride, Span<ushort> pixels)
    {
        var macroblockSize = BlockRows * blockColumns;
        var blocks = slice.Macroblocks * macroblockSize;
        var coefficients = new int[blocks * BlockValues];
        ProResTestCoefficients.Read(encoded, blocks, coefficients);

        Span<int> block = stackalloc int[BlockValues];
        for (var index = 0; index < blocks; index++)
        {
            var inMacroblock = index % macroblockSize;
            var x = (((slice.Column + (index / macroblockSize)) * blockColumns) + (inMacroblock % blockColumns)) * BlockSide;
            var y = ((slice.Row * BlockRows) + (inMacroblock / blockColumns)) * BlockSide;
            Unscan(coefficients.AsSpan(index), blocks, block);
            RenderBlock(block, slice.Scale, x, y, new(stride, pixels));
        }
    }

    /// <summary>Recovers the natural frequency layout of one block.</summary>
    /// <param name="coefficients">The coefficient array starting at this block's DC value.</param>
    /// <param name="blocks">The number of blocks between consecutive frequencies.</param>
    /// <param name="destination">The natural-order transform block.</param>
    private static void Unscan(ReadOnlySpan<int> coefficients, int blocks, Span<int> destination)
    {
        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = coefficients[blocks * ScannedFrequency[index]];
        }
    }

    /// <summary>Applies the inverse transform and discards pixels outside the display extent.</summary>
    /// <param name="block">The natural-order quantized coefficients.</param>
    /// <param name="scale">The inverse quantization and ten-bit amplitude factor.</param>
    /// <param name="x">The horizontal block position.</param>
    /// <param name="y">The vertical block position.</param>
    /// <param name="target">The displayed destination plane.</param>
    private static void RenderBlock(ReadOnlySpan<int> block, int scale, int x, int y, TestPlane target)
    {
        var width = Math.Min(BlockSide, target.Stride - x);
        var height = Math.Min(BlockSide, target.Height - y);
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                var value = Sample(block, column, row) * scale;
                target.Store(x + column, y + row, (ushort)Math.Clamp((int)Math.Round(value + SampleCenter), 0, SampleMaximum));
            }
        }
    }

    /// <summary>Applies the two-dimensional inverse transform formula at one sample position.</summary>
    /// <param name="block">The natural-order frequencies.</param>
    /// <param name="x">The column within the block.</param>
    /// <param name="y">The row within the block.</param>
    /// <returns>The transformed value before rescaling and recentring.</returns>
    private static double Sample(ReadOnlySpan<int> block, int x, int y)
    {
        var sum = 0D;
        for (var verticalFrequency = 0; verticalFrequency < BlockSide; verticalFrequency++)
        {
            for (var horizontalFrequency = 0; horizontalFrequency < BlockSide; horizontalFrequency++)
            {
                sum += block[(verticalFrequency * BlockSide) + horizontalFrequency] * Basis[(x * BlockSide) + horizontalFrequency] * Basis[(y * BlockSide) + verticalFrequency];
            }
        }

        return sum;
    }

    /// <summary>Builds the normalized one-dimensional cosine basis for the scalar oracle.</summary>
    /// <returns>The 64 basis coefficients.</returns>
    private static double[] CreateBasis()
    {
        const int Two = 2;
        var basis = new double[BlockValues];
        for (var position = 0; position < BlockSide; position++)
        {
            basis[position * BlockSide] = BasisScale / Math.Sqrt(Two);
            for (var frequency = 1; frequency < BlockSide; frequency++)
            {
                var angle = ((Two * position) + 1) * frequency * Math.PI / (BlockSide * Two);
                basis[(position * BlockSide) + frequency] = BasisScale * Math.Cos(angle);
            }
        }

        return basis;
    }

    /// <summary>Tracks the extent of one writable plane.</summary>
    /// <param name="stride">Its display width in samples.</param>
    /// <param name="pixels">Its tightly packed destination samples.</param>
    private readonly ref struct TestPlane(int stride, Span<ushort> pixels)
    {
        /// <summary>The tightly packed destination samples.</summary>
        private readonly Span<ushort> _pixels = pixels;

        /// <summary>Gets the display width.</summary>
        internal int Stride { get; } = stride;

        /// <summary>Gets the display height.</summary>
        internal int Height => _pixels.Length / Stride;

        /// <summary>Stores one previously bounded sample.</summary>
        /// <param name="x">The column.</param>
        /// <param name="y">The row.</param>
        /// <param name="value">The reconstructed component value.</param>
        internal void Store(int x, int y, ushort value) => _pixels[(y * Stride) + x] = value;
    }
}
