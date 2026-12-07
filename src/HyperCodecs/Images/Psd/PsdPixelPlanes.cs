// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Psd;

/// <summary>References the colour and alpha samples without copying them.</summary>
/// <param name="first">The first colour plane.</param>
/// <param name="second">The second colour plane, if present.</param>
/// <param name="third">The third colour plane, if present.</param>
/// <param name="fourth">The fourth colour plane, if present.</param>
/// <param name="alpha">The merged transparency plane, if present.</param>
internal readonly ref struct PsdPixelPlanes(
    ReadOnlySpan<byte> first,
    ReadOnlySpan<byte> second,
    ReadOnlySpan<byte> third,
    ReadOnlySpan<byte> fourth,
    ReadOnlySpan<byte> alpha)
{
    /// <summary>Gets the first colour component.</summary>
    internal ReadOnlySpan<byte> First { get; } = first;

    /// <summary>Gets the second colour component, if present.</summary>
    internal ReadOnlySpan<byte> Second { get; } = second;

    /// <summary>Gets the third colour component, if present.</summary>
    internal ReadOnlySpan<byte> Third { get; } = third;

    /// <summary>Gets the fourth colour component, if present.</summary>
    internal ReadOnlySpan<byte> Fourth { get; } = fourth;

    /// <summary>Gets the alpha component, if present.</summary>
    internal ReadOnlySpan<byte> Alpha { get; } = alpha;

    /// <summary>Views a corresponding scanline in each present plane.</summary>
    /// <param name="offset">The byte offset of the scanline within a plane.</param>
    /// <param name="length">The scanline byte count.</param>
    /// <returns>References to the scanline components.</returns>
    internal PsdPixelPlanes Slice(int offset, int length) =>
        new(First.Slice(offset, length), Row(Second, offset, length), Row(Third, offset, length), Row(Fourth, offset, length), Row(Alpha, offset, length));

    /// <summary>Returns a scanline or an empty span for an absent plane.</summary>
    /// <param name="source">The component plane.</param>
    /// <param name="offset">The byte offset of the scanline.</param>
    /// <param name="length">The scanline byte count.</param>
    /// <returns>The requested scanline if the component exists.</returns>
    private static ReadOnlySpan<byte> Row(ReadOnlySpan<byte> source, int offset, int length) => source.IsEmpty ? [] : source.Slice(offset, length);
}
