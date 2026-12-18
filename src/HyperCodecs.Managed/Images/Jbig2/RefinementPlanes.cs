// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Samples the packed output and reference bitmaps in output coordinates.</summary>
/// <param name="geometry">The sizes and relative origins of the bitmaps.</param>
/// <param name="output">The packed refined bitmap.</param>
/// <param name="reference">The packed reference bitmap.</param>
internal readonly ref struct RefinementPlanes(RefinementGeometry geometry, ReadOnlySpan<byte> output, ReadOnlySpan<byte> reference)
{
    /// <summary>The packed bitmap being produced.</summary>
    private readonly ReadOnlySpan<byte> _output = output;

    /// <summary>The packed bitmap used as the refinement reference.</summary>
    private readonly ReadOnlySpan<byte> _reference = reference;

    /// <summary>The packed row stride of the output.</summary>
    private readonly int _outputStride = BilevelBitmap.GetStride(geometry.Size.Width);

    /// <summary>The packed row stride of the unrefined reference.</summary>
    private readonly int _referenceStride = BilevelBitmap.GetStride(geometry.ReferenceSize.Width);

    /// <summary>Gets the width of the output bitmap.</summary>
    internal int Width => geometry.Size.Width;

    /// <summary>Reads a decoded pixel, or white outside the decoded bitmap.</summary>
    /// <param name="x">The output column coordinate.</param>
    /// <param name="y">The output row coordinate.</param>
    /// <returns>The selected pixel's black-one value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int SampleOutput(int x, int y) => Sample(_output, geometry.Size, _outputStride, x, y);

    /// <summary>Reads a reference pixel, or white outside the reference bitmap.</summary>
    /// <param name="x">The output column coordinate.</param>
    /// <param name="y">The output row coordinate.</param>
    /// <returns>The selected pixel's black-one value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int SampleReference(int x, int y) =>
        Sample(_reference, geometry.ReferenceSize, _referenceStride, (long)x - geometry.OffsetX, (long)y - geometry.OffsetY);

    /// <summary>Reads a black-one pixel with zero extension outside the bitmap.</summary>
    /// <param name="bitmap">The packed pixels.</param>
    /// <param name="size">The bitmap size.</param>
    /// <param name="stride">The packed row stride.</param>
    /// <param name="x">The column coordinate.</param>
    /// <param name="y">The row coordinate.</param>
    /// <returns>The selected pixel, or zero outside the bitmap.</returns>
    private static int Sample(ReadOnlySpan<byte> bitmap, ImageSize size, int stride, long x, long y) =>
        (ulong)x < (uint)size.Width && (ulong)y < (uint)size.Height
            ? BilevelBitmap.Get(bitmap, stride, (int)x, (int)y)
            : 0;
}
