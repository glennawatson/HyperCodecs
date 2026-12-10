// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The boxes of a Gaussian and what to do with each blurred row. It holds a span, so it is a ref struct, not a record.</summary>
/// <param name="boxes">The three boxes.</param>
/// <param name="blurred">Empty to blur in place, or a working row to sharpen against.</param>
/// <param name="amount">How far a sharpened pixel moves away from its blur.</param>
[DebuggerDisplay("GaussianFinish Boxes {Boxes}, Amount {Amount}")]
internal readonly ref struct GaussianFinish(GaussianBoxes boxes, Span<byte> blurred, float amount)
{
    /// <summary>Gets the three boxes.</summary>
    internal GaussianBoxes Boxes { get; } = boxes;

    /// <summary>Gets the working row to sharpen against, or empty to blur in place.</summary>
    internal Span<byte> Blurred { get; } = blurred;

    /// <summary>Gets how far a sharpened pixel moves away from its blur.</summary>
    internal float Amount { get; } = amount;
}
