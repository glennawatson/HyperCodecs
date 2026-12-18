// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Operations shared by packed four-byte image layouts.</summary>
internal static class PackedRedGreenBlueAlphaSamples
{
    /// <summary>The byte permutation that swaps red with blue in four packed pixels.</summary>
    internal static readonly Vector128<byte> RedBlueSwap =
        Vector128.Create((byte)0x02, 0x01, 0x00, 0x03, 0x06, 0x05, 0x04, 0x07, 0x0A, 0x09, 0x08, 0x0B, 0x0E, 0x0D, 0x0C, 0x0F);

    /// <summary>Rounds four bounded weighted samples to the nearest byte, with ties rounded up.</summary>
    /// <param name="totals">The channel sums, at most 255 times the corresponding weight.</param>
    /// <param name="weights">The nonzero weights, each at most 65,025.</param>
    /// <returns>The rounded samples in the original lane order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<uint> DivideRound(Vector128<uint> totals, Vector128<uint> weights)
    {
        // The rounded numerators are below 2^24 and exact as singles. A nonintegral
        // quotient is at least 1/65,025 from an integer, beyond the rounding error below 256.
        var numerator = Vector128.ConvertToSingle((totals + (weights >> 1)).AsInt32());
        return Vector128.ConvertToInt32Native(numerator / Vector128.ConvertToSingle(weights.AsInt32())).AsUInt32();
    }

    /// <summary>Packs four byte-valued lanes into a native word in lane order.</summary>
    /// <param name="channels">The four byte-valued samples.</param>
    /// <returns>The packed native word.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint PackChannels(Vector128<uint> channels) =>
        Vector128.Narrow(Vector128.Narrow(channels, Vector128<uint>.Zero), Vector128<ushort>.Zero).AsUInt32().ToScalar();

    /// <summary>Recovers one straight colour component by rounding to the nearest byte.</summary>
    /// <param name="component">The premultiplied colour sample.</param>
    /// <param name="alpha">The nonzero opacity.</param>
    /// <returns>The straight sample clamped to the byte range.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Unpremultiply(int component, int alpha) =>
        Math.Min(byte.MaxValue, ((component * byte.MaxValue) + (alpha / sizeof(ushort))) / alpha);
}
