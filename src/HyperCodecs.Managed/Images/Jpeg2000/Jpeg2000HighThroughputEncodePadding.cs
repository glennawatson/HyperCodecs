// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Sizes the zero-exponent border around an high throughput encoder plane.</summary>
internal static class Jpeg2000HighThroughputEncodePadding
{
    /// <summary>The columns added after each row: the odd-width quad column and the north-east context column.</summary>
    internal const int RightPadding = 2;

    /// <summary>Gets the distance between padded rows.</summary>
    /// <param name="width">The block width.</param>
    /// <returns>The padded row length.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Stride(int width) => width + 1 + RightPadding;

    /// <summary>Gets the padded storage needed for a block.</summary>
    /// <param name="width">The block width.</param>
    /// <param name="height">The block height.</param>
    /// <returns>The number of elements in each padded array.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Area(int width, int height) => Stride(width) * (1 + height + (height & 1));
}
