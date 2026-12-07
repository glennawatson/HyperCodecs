// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Maps a component's non-interleaved scan into the interleaved buffer.</summary>
/// <param name="Columns">The number of visible blocks per scan row.</param>
/// <param name="Rows">The number of visible block rows.</param>
/// <param name="Horizontal">The number of adjacent blocks across one interleaved MCU.</param>
/// <param name="Vertical">The number of block rows in one interleaved MCU.</param>
/// <param name="Offset">The coefficient offset of the first block within an MCU.</param>
/// <param name="Pair">The DC and AC table pair.</param>
internal readonly record struct JpegProgressiveComponent(int Columns, int Rows, int Horizontal, int Vertical, int Offset, int Pair)
{
    /// <summary>Gets the number of coefficients across the component's part of one MCU row.</summary>
    internal int RowSamples => Horizontal * JpegDctOrder.Coefficients;

    /// <summary>Gets the number of coefficients for this component in one full MCU.</summary>
    internal int UnitSamples => RowSamples * Vertical;
}
