// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The decoded bitplanes in most-significant-bit order and the internal composition operator.</summary>
/// <param name="pixels">The successive packed bitplanes.</param>
/// <param name="planeLength">The length of a single packed plane.</param>
/// <param name="operation">The operator used when placing each pattern.</param>
internal readonly ref struct HalftoneCompositionPlaneSet(ReadOnlySpan<byte> pixels, int planeLength, byte operation)
{
    /// <summary>Gets the packed binary bitplanes.</summary>
    internal ReadOnlySpan<byte> Pixels { get; } = pixels;

    /// <summary>Gets the length of each packed plane.</summary>
    internal int PlaneLength { get; } = planeLength;

    /// <summary>Gets the combination operator applied to patterns.</summary>
    internal byte Operation { get; } = operation;
}
