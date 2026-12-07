// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Fits;

/// <summary>Grows the operation's pooled FITS heap as compressed data is written.</summary>
internal static class FitsTileHeap
{
    /// <summary>Ensures that the heap can store the bytes after its initialized prefix.</summary>
    /// <param name="heap">The existing heap array, or null for the first write.</param>
    /// <param name="used">The count of bytes to preserve.</param>
    /// <param name="additional">The byte count required after the prefix.</param>
    /// <returns>The heap with the requested space.</returns>
    internal static byte[] EnsureCapacity(byte[]? heap, int used, int additional)
    {
        var required = checked(used + additional);
        if (heap is null)
        {
            return ArrayPool<byte>.Shared.Rent(required);
        }

        if (heap.Length >= required)
        {
            return heap;
        }

        var next = ArrayPool<byte>.Shared.Rent(required);
        heap.AsSpan(0, used).CopyTo(next);
        ArrayPool<byte>.Shared.Return(heap);
        return next;
    }
}
