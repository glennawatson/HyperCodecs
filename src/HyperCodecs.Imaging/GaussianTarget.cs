// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>The pixels a Gaussian writes into and what it does with each blurred row. It holds spans, so it is a ref struct, not a record.</summary>
/// <param name="pixels">The pixels.</param>
/// <param name="layout">The layout.</param>
/// <param name="finish">The boxes and the sharpening settings.</param>
[DebuggerDisplay("GaussianTarget Layout {Layout}, Finish {Finish}")]
internal readonly ref struct GaussianTarget(Span<byte> pixels, ImageBufferLayout layout, GaussianFinish finish)
{
    /// <summary>Gets the pixels.</summary>
    internal Span<byte> Pixels { get; } = pixels;

    /// <summary>Gets the layout.</summary>
    internal ImageBufferLayout Layout { get; } = layout;

    /// <summary>Gets the boxes and the sharpening settings.</summary>
    internal GaussianFinish Finish { get; } = finish;
}
