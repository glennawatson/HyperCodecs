// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Annex P fill samples for the three planes of a picture.</summary>
/// <param name="Luma">The luma sample.</param>
/// <param name="BlueDifference">The blue-difference chroma sample.</param>
/// <param name="RedDifference">The red-difference chroma sample.</param>
[System.Diagnostics.DebuggerDisplay("Y={Luma}, Cb={BlueDifference}, Cr={RedDifference}")]
public readonly record struct H263WarpColor(byte Luma, byte BlueDifference, byte RedDifference);
