// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>A packed black-one symbol bitmap owned by a page or one text instance.</summary>
/// <param name="Size">The symbol dimensions.</param>
/// <param name="Buffer">The rented pixel storage.</param>
/// <param name="Length">The occupied packed byte count.</param>
internal readonly record struct SymbolBitmap(ImageSize Size, byte[] Buffer, int Length)
{
    /// <summary>Gets the symbol pixels without unused rental capacity.</summary>
    internal Span<byte> Pixels => Buffer.AsSpan(0, Length);

    /// <summary>Rents a bitmap for one symbol.</summary>
    /// <param name="size">The symbol dimensions.</param>
    /// <returns>The bitmap and its rental.</returns>
    /// <exception cref="InvalidDataException">The symbol declares more pixels than a dictionary may hold.</exception>
    internal static SymbolBitmap Rent(ImageSize size)
    {
        if ((long)size.Width * size.Height > Jbig2Limits.MaximumSymbolPixels)
        {
            throw new InvalidDataException("The JBIG2 symbol is larger than the supported size.");
        }

        var length = BilevelBitmap.GetStride(size.Width) * size.Height;
        return new(size, ArrayPool<byte>.Shared.Rent(length), length);
    }

    /// <summary>Returns the symbol's storage when its owner no longer needs it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Release() => ArrayPool<byte>.Shared.Return(Buffer);
}
