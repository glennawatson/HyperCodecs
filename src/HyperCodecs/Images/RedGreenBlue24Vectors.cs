// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Expands packed RGB triples to four-byte pixels with a zero fourth byte.</summary>
internal static class RedGreenBlue24Vectors
{
    /// <summary>The number of input bytes required for four RGB triples.</summary>
    internal const int GroupBytes = 12;

    /// <summary>Inserts a zero byte after each RGB triple in the first twelve lanes.</summary>
    private static readonly Vector128<byte> FirstIndices = Vector128.Create((byte)0x00, 0x01, 0x02, 0xFF, 0x03, 0x04, 0x05, 0xFF, 0x06, 0x07, 0x08, 0xFF, 0x09, 0x0A, 0x0B, 0xFF);

    /// <summary>Inserts a zero byte after each RGB triple in the last twelve lanes.</summary>
    private static readonly Vector128<byte> LastIndices = Vector128.Create((byte)0x04, 0x05, 0x06, 0xFF, 0x07, 0x08, 0x09, 0xFF, 0x0A, 0x0B, 0x0C, 0xFF, 0x0D, 0x0E, 0x0F, 0xFF);

    /// <summary>Expands the four triples at the start of the vector.</summary>
    /// <param name="bytes">A vector beginning with four RGB triples.</param>
    /// <returns>Four RGBX pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<byte> ExpandFirst(Vector128<byte> bytes) => Vector128.Shuffle(bytes, FirstIndices);

    /// <summary>Expands eight triples with two overlapping loads that stay within the source span.</summary>
    /// <param name="source">Exactly eight packed RGB triples.</param>
    /// <param name="first">Receives the first four RGBX pixels.</param>
    /// <param name="last">Receives the last four RGBX pixels.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ExpandEight(ReadOnlySpan<byte> source, out Vector128<byte> first, out Vector128<byte> last)
    {
        ref var start = ref MemoryMarshal.GetReference(source);
        first = ExpandFirst(Vector128.LoadUnsafe(ref start));
        last = Vector128.Shuffle(Vector128.LoadUnsafe(ref start, (nuint)(source.Length - Vector128<byte>.Count)), LastIndices);
    }
}
