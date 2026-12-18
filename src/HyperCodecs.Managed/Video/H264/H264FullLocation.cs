// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>A location relative to the upper-left corner of a macroblock, as the derivation of neighbouring locations gives it.</summary>
/// <param name="Address">The address of the macroblock that holds the location, or -1 when it is not available.</param>
/// <param name="X">The column within that macroblock.</param>
/// <param name="Y">The row within that macroblock.</param>
internal readonly record struct H264FullLocation(int Address, int X, int Y)
{
    /// <summary>Gets the location that is not available.</summary>
    internal static H264FullLocation Unavailable => new(-1, 0, 0);

    /// <summary>Gets a value indicating whether the location is available.</summary>
    internal bool IsAvailable => Address >= 0;
}
