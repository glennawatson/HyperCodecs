// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds the routed logical samples for one scanline.</summary>
/// <param name="luma">The luma sample source.</param>
/// <param name="blueChroma">The Cb sample source.</param>
/// <param name="redChroma">The Cr sample source.</param>
/// <param name="alpha">The optional opacity sample source.</param>
[DebuggerDisplay("Y = {Luma}, Cb = {BlueChroma}, Cr = {RedChroma}")]
internal readonly ref struct Jpeg2000LumaChromaRowsSources(Jpeg2000RowChannel luma, Jpeg2000RowChannel blueChroma, Jpeg2000RowChannel redChroma, Jpeg2000RowChannel alpha)
{
    /// <summary>Gets the luma sample source.</summary>
    internal Jpeg2000RowChannel Luma { get; } = luma;

    /// <summary>Gets the Cb sample source.</summary>
    internal Jpeg2000RowChannel BlueChroma { get; } = blueChroma;

    /// <summary>Gets the Cr sample source.</summary>
    internal Jpeg2000RowChannel RedChroma { get; } = redChroma;

    /// <summary>Gets the optional opacity sample source.</summary>
    internal Jpeg2000RowChannel Alpha { get; } = alpha;
}
