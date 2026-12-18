// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Locates the coded unit's blocks in one padded component plane.</summary>
/// <param name="First">The first block index in the plane.</param>
/// <param name="Width">The number of blocks in a row of the unit.</param>
/// <param name="Height">The number of block rows in the unit.</param>
internal readonly record struct JpegUnitBlockWindow(int First, int Width, int Height)
{
    /// <summary>Maps an interleaved or single-component coded unit to the blocks of one component.</summary>
    /// <param name="unit">The coded unit in scan order.</param>
    /// <param name="component">The padded component geometry.</param>
    /// <returns>The rectangular window in block coordinates.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static JpegUnitBlockWindow Locate(JpegDiscreteCosineTransformUnit unit, in JpegComponent component)
    {
        var width = unit.Interleaved ? component.Sampling.Width : 1;
        var height = unit.Interleaved ? component.Sampling.Height : 1;
        var first = component.Offset + (unit.Column * width) + (unit.Row * height * component.Stride);
        return new(first, width, height);
    }

    /// <summary>Gets the coefficient storage for a block in the window.</summary>
    /// <param name="coefficients">The frame's padded coefficient planes.</param>
    /// <param name="index">The index across all planes, in blocks.</param>
    /// <returns>The block's coefficient span.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Span<int> BlockAt(Span<int> coefficients, int index) =>
        coefficients.Slice(index * JpegDiscreteCosineTransformOrder.Coefficients, JpegDiscreteCosineTransformOrder.Coefficients);
}
