// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jbig2;

/// <summary>A page-owned symbol export list that borrows bitmap storage from the page.</summary>
/// <param name="Buffer">The rented symbol entries, or null for an empty export.</param>
/// <param name="Count">The occupied entry count.</param>
internal readonly record struct SymbolExports(SymbolBitmap[]? Buffer, int Count)
{
    /// <summary>Gets the live entries, without unused pool capacity.</summary>
    internal Span<SymbolBitmap> Symbols => Buffer.AsSpan(0, Count);

    /// <summary>Rents a list of the declared size.</summary>
    /// <param name="count">The validated export count.</param>
    /// <returns>The page-owned list.</returns>
    internal static SymbolExports Rent(int count) => count == 0 ? default : new(ArrayPool<SymbolBitmap>.Shared.Rent(count), count);

    /// <summary>Returns the list without returning any borrowed bitmap.</summary>
    internal void Release()
    {
        if (Buffer is { } buffer)
        {
            ArrayPool<SymbolBitmap>.Shared.Return(buffer, clearArray: true);
        }
    }
}
