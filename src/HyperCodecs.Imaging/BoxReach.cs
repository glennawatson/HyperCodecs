// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>How many pixels before and after each pixel a box average covers. They differ by one for the off-centre boxes of an even-sized box.</summary>
/// <param name="Before">The pixels before.</param>
/// <param name="After">The pixels after.</param>
[DebuggerDisplay("BoxReach Before {Before}, After {After}")]
internal readonly record struct BoxReach(int Before, int After)
{
    /// <summary>Gets the most pixels the box covers.</summary>
    internal int Size => Before + After + 1;

    /// <summary>Gets how many pixels the box covers around a position, leaving out those past either end.</summary>
    /// <param name="position">The position.</param>
    /// <param name="length">The number of pixels.</param>
    /// <returns>The covered count, at least one.</returns>
    internal int Covered(int position, int length) => Math.Min(length - 1, position + After) - Math.Max(0, position - Before) + 1;
}
