// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The decoded motion state of one macroblock, for differential and overlapped prediction.</summary>
/// <param name="Vectors">The four luma vectors, zero for intra and skipped blocks.</param>
/// <param name="IsIntra">Whether overlapped prediction substitutes the local vector for this block.</param>
internal readonly record struct H263MotionFieldEntry(H263LumaMotion Vectors, bool IsIntra)
{
    /// <summary>Gets the vectors usable for overlap, or null when they must be substituted.</summary>
    internal H263LumaMotion? ForOverlap => IsIntra ? null : Vectors;
}
