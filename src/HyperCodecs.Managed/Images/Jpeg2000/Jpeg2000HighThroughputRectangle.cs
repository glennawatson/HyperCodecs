// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Identifies one strided code-block inside a tile-component plane.</summary>
/// <typeparam name="T">The signed coefficient type: 32-bit for the ordinary plane, 64-bit for the wide plane.</typeparam>
/// <param name="samples">Coefficient storage beginning at the block's top-left sample.</param>
/// <param name="width">The decoded code-block width.</param>
/// <param name="height">The decoded code-block height.</param>
/// <param name="stride">The stride of the backing plane.</param>
internal readonly ref struct Jpeg2000HighThroughputRectangle<T>(Span<T> samples, int width, int height, int stride)
    where T : unmanaged
{
    /// <summary>The coefficient storage starting at the block origin.</summary>
    private readonly Span<T> _samples = samples;

    /// <summary>Gets the clipped width of the code-block.</summary>
    internal int Width { get; } = width;

    /// <summary>Gets the clipped height of the code-block.</summary>
    internal int Height { get; } = height;

    /// <summary>Gets one exact block row, excluding coefficients held by neighbouring blocks.</summary>
    /// <param name="y">The row relative to the block's top.</param>
    /// <returns>The requested coefficient row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<T> GetRow(int y) => _samples.Slice(y * stride, Width);
}
