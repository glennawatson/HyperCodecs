// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The positioned tile output and optional JP2 channel mapping.</summary>
/// <param name="output">The packed or native output.</param>
/// <param name="palette">The palette used for packed output.</param>
internal readonly ref struct Jpeg2000SampledTileDestination(Jpeg2000TileOutput output, Jp2Palette palette)
{
    /// <summary>Gets the positioned tile output.</summary>
    internal Jpeg2000TileOutput Output { get; } = output;

    /// <summary>Gets the optional palette and channel mapping.</summary>
    internal Jp2Palette Palette { get; } = palette;
}
