// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Identifies the packed source rows and valid tail bits used by arithmetic template 0.</summary>
/// <param name="current">The current row.</param>
/// <param name="previous">The row at y-1, or empty above the image.</param>
/// <param name="older">The row at y-2, or empty above the image.</param>
/// <param name="tailMask">The valid bits in each row's final byte.</param>
/// <param name="tailPixels">The number of valid bits in each row's final byte.</param>
internal readonly ref struct GenericArithmeticRowWindow(
    ReadOnlySpan<byte> current,
    ReadOnlySpan<byte> previous,
    ReadOnlySpan<byte> older,
    byte tailMask,
    int tailPixels)
{
    /// <summary>Gets the current packed row.</summary>
    internal ReadOnlySpan<byte> Current { get; } = current;

    /// <summary>Gets the packed row at y-1.</summary>
    internal ReadOnlySpan<byte> Previous { get; } = previous;

    /// <summary>Gets the packed row at y-2.</summary>
    internal ReadOnlySpan<byte> Older { get; } = older;

    /// <summary>Gets the mask for the valid bits in the last byte.</summary>
    internal byte TailMask { get; } = tailMask;

    /// <summary>Gets the number of valid bits in the last byte.</summary>
    internal int TailPixels { get; } = tailPixels;
}
