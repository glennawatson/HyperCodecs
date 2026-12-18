// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The first macroblock, slice width and initial quantizer read from an Annex K header.</summary>
/// <param name="FirstAddress">The first macroblock address in picture raster order.</param>
/// <param name="Columns">The width of a rectangular slice, or zero for a free-running slice.</param>
/// <param name="Quantizer">The luma quantizer at the start of the slice.</param>
internal readonly record struct H263SliceRegion(int FirstAddress, int Columns, int Quantizer)
{
    /// <summary>Gets the frame identifier, or -1 when the abbreviated header omits it.</summary>
    internal int FrameIdentifier { get; init; }
}
