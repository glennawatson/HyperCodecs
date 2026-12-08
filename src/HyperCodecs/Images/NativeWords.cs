// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images;

/// <summary>Converts between little-endian numeric values and the words that are stored in memory in the byte order of the platform.</summary>
internal static class NativeWords
{
    /// <summary>Swaps the bytes of a word on big-endian platforms, so that its in-memory bytes and its little-endian numeric value correspond.</summary>
    /// <param name="value">Either the little-endian numeric value or the word holding those bytes in memory.</param>
    /// <returns>The other form of the same bytes, which equals <paramref name="value"/> on little-endian platforms.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Reorder(uint value) =>
        BinaryPrimitives.ReadUInt32LittleEndian(MemoryMarshal.AsBytes(new ReadOnlySpan<uint>(in value)));
}
