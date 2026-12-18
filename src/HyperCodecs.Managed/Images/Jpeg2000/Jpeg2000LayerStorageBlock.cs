// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The header state and accumulated codeword segment of a code-block.</summary>
/// <param name="First">The first contribution's one-based index, or zero for no positive-length contribution.</param>
/// <param name="Last">The last contribution's one-based index.</param>
/// <param name="Bytes">The number of bytes in the current segment.</param>
/// <param name="Scratch">The largest reassembly buffer needed for a split segment.</param>
/// <param name="Passes">The cumulative coding pass count.</param>
/// <param name="PackedPlanes">The significant plane count and the high throughput cleanup tracking state.</param>
/// <param name="LengthBits">The Lblock field carried between layers.</param>
internal readonly record struct Jpeg2000LayerStorageBlock(int First, int Last, int Bytes, int Scratch, ushort Passes, ushort PackedPlanes, int LengthBits)
{
    /// <summary>Bits for the plane count, including a possible one-byte Maxshift.</summary>
    private const int PlaneBits = 9;

    /// <summary>Gets the number of significant magnitude planes from the first inclusion.</summary>
    internal int Planes => PackedPlanes & ((1 << PlaneBits) - 1);

    /// <summary>Gets the high throughput cleanup state without widening the per-block record.</summary>
    internal Jpeg2000HighThroughputPacket.Cleanup HighThroughputCleanup => (Jpeg2000HighThroughputPacket.Cleanup)(PackedPlanes >> PlaneBits);

    /// <summary>Combines the plane count and high throughput cleanup state into the existing depth field.</summary>
    /// <param name="planes">The significant count, bounded by the nominal limit and one-byte Maxshift.</param>
    /// <param name="cleanup">The most recent high throughput cleanup state.</param>
    /// <returns>The packed state.</returns>
    internal static ushort PackPlanes(int planes, Jpeg2000HighThroughputPacket.Cleanup cleanup) => (ushort)(planes | ((int)cleanup << PlaneBits));
}
