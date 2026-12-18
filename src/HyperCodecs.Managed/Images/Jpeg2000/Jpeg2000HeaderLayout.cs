// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The size and layout read from SIZ.</summary>
/// <param name="Grid">The partition of the reference grid into tiles.</param>
/// <param name="Position">The first byte after the SIZ marker segment.</param>
/// <param name="Components">The component count.</param>
/// <param name="IsFullPrecision">Whether every component uses unsigned, full-resolution, 8-bit samples.</param>
internal readonly record struct Jpeg2000HeaderLayout(Jpeg2000TileGrid Grid, int Position, int Components, bool IsFullPrecision)
{
    /// <summary>Gets whether SIZ advertises an Annex K point transform.</summary>
    internal bool HasNonlinearity { get; init; }

    /// <summary>Gets whether SIZ advertises an Annex J multiple component transform.</summary>
    internal bool HasDecorrelation { get; init; }

    /// <summary>Gets the image dimensions after removing the reference-grid offset.</summary>
    internal ImageSize Size => Grid.Image.Size;
}
