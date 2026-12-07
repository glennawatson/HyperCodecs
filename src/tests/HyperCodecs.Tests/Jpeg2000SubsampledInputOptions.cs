// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>The generated image and coding style.</summary>
/// <param name="Size">The image extent in the reference grid.</param>
/// <param name="Tile">The nominal tile extent.</param>
/// <param name="Levels">The number of wavelet decompositions.</param>
/// <param name="Layers">The signalled quality-layer count.</param>
/// <param name="Order">The transmission order.</param>
/// <param name="OddOrigin">Whether to start the image and tiles at distinct odd coordinates.</param>
/// <param name="Patterned">Whether to vary sample values by position.</param>
internal readonly record struct Jpeg2000SubsampledInputOptions(ImageSize Size, ImageSize Tile, int Levels, ushort Layers, Jpeg2000Progression Order, bool OddOrigin, bool Patterned)
{
    /// <summary>The COD representation of a square 16-sample precinct.</summary>
    private const byte PrecinctExponents = 0x44;

    /// <summary>Gets the irreversible quantization step, or zero for reversible encoding.</summary>
    internal float QuantizationStep { get; init; }

    /// <summary>Gets the encoded width and height exponents of every precinct.</summary>
    internal byte PrecinctExponent { get; init; } = PrecinctExponents;
}
