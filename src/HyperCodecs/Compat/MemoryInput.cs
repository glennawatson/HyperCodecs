// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Compat;

/// <summary>Wraps read-only image bytes for APIs that read streams.</summary>
internal static class MemoryInput
{
    /// <summary>Finds the owner that must stay alive when a span borrows managed or unmanaged memory from it.</summary>
    /// <param name="source">The memory backing a borrowed span.</param>
    /// <returns>The owner, or null when the span itself keeps its storage alive.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static MemoryManager<byte>? GetOwner(ReadOnlyMemory<byte> source) =>
        MemoryMarshal.TryGetMemoryManager<byte, MemoryManager<byte>>(source, out var owner) ? owner : null;

    /// <summary>Opens the bytes at position zero.</summary>
    /// <param name="source">The encoded data.</param>
    /// <returns>A read-only stream.</returns>
    internal static Stream Open(ReadOnlyMemory<byte> source)
    {
#if NET11_0_OR_GREATER
        return new ReadOnlyMemoryStream(source);
#else
        return MemoryMarshal.TryGetArray(source, out var segment) && segment.Array is { } array
            ? new MemoryStream(array, segment.Offset, segment.Count, writable: false)
            : new MemoryInputStream(source);
#endif
    }
}
