// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Contains original coefficients and the significance state produced by the scan.</summary>
/// <typeparam name="T">The signed coefficient type.</typeparam>
/// <param name="values">The coefficients as sign-magnitude words.</param>
/// <param name="signs">The sign of each significant coefficient, or zero.</param>
/// <param name="flags">The cached neighborhood and pass states.</param>
/// <param name="size">The clipped block dimensions.</param>
/// <param name="contextBase">The significance table offset for its orientation.</param>
/// <param name="verticalCausal">Whether to ignore significance from the following stripe.</param>
internal readonly ref struct Jpeg2000EncodeBlockWorkspace<T>(ReadOnlySpan<T> values, Span<sbyte> signs, Span<byte> flags, ImageSize size, int contextBase, bool verticalCausal)
    where T : unmanaged, IBinaryInteger<T>
{
    /// <summary>Gets the original padded coefficients.</summary>
    internal ReadOnlySpan<T> Values { get; } = values;

    /// <summary>Gets the significance signs.</summary>
    internal Span<sbyte> Signs { get; } = signs;

    /// <summary>Gets the neighborhood and pass states.</summary>
    internal Span<byte> Flags { get; } = flags;

    /// <summary>Gets the block dimensions.</summary>
    internal ImageSize Size { get; } = size;

    /// <summary>Gets the context table offset for the orientation.</summary>
    internal int ContextBase { get; } = contextBase;

    /// <summary>Gets whether to ignore significance from the following stripe.</summary>
    internal bool VerticalCausal { get; } = verticalCausal;

    /// <summary>Gets the padded row distance.</summary>
    internal int Stride => Size.Width + Jpeg2000EncodeBlock.Border;
}
