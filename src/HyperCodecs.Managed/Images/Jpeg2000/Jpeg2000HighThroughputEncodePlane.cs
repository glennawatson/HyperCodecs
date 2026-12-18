// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A code-block's magnitude exponents and MagSgn values, padded with zero exponents on every side the quad scan reads.</summary>
/// <typeparam name="TCode">The MagSgn value type: 32-bit for subbands of up to 22 bits, 64-bit for deeper ones.</typeparam>
/// <param name="exponents">The padded exponents E of T.814 F.1.</param>
/// <param name="codes">The padded MagSgn values v = s + 2(mu - 1), meaningful only where the exponent is nonzero.</param>
/// <param name="width">The block width.</param>
/// <param name="height">The block height.</param>
/// <remarks>Row <c>-1</c>, column <c>-1</c>, two columns after the block and the row after an odd final row hold zero exponents.</remarks>
internal readonly ref struct Jpeg2000HighThroughputEncodePlane<TCode>(Span<int> exponents, Span<TCode> codes, int width, int height)
    where TCode : unmanaged
{
    /// <summary>Gets the padded exponents.</summary>
    internal Span<int> Exponents { get; } = exponents;

    /// <summary>Gets the padded MagSgn values.</summary>
    internal Span<TCode> Codes { get; } = codes;

    /// <summary>Gets the block width.</summary>
    internal int Width { get; } = width;

    /// <summary>Gets the block height.</summary>
    internal int Height { get; } = height;

    /// <summary>Gets the distance between padded rows.</summary>
    internal int Stride => Jpeg2000HighThroughputEncodePadding.Stride(Width);

    /// <summary>Gets the index of a block row's first sample.</summary>
    /// <param name="y">The block row, from -1 through the padded height.</param>
    /// <returns>The index in the padded arrays.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int RowStart(int y) => ((y + 1) * Stride) + 1;
}
