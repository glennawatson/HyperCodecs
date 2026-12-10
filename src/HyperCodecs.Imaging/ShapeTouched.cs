// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The cells of a row's area buffer that hold anything, so only they are summed and cleared.</summary>
/// <param name="First">The first cell, or <see cref="int.MaxValue"/> when none.</param>
/// <param name="Last">The last cell, or -1 when none.</param>
[DebuggerDisplay("ShapeTouched First {First}, Last {Last}")]
internal readonly record struct ShapeTouched(int First, int Last)
{
    /// <summary>Gets a range that holds nothing.</summary>
    internal static ShapeTouched None => new(int.MaxValue, -1);

    /// <summary>Gets whether any cell was written.</summary>
    internal bool IsEmpty => Last < First;

    /// <summary>Widens the range to hold more cells.</summary>
    /// <param name="first">The first new cell.</param>
    /// <param name="last">The last new cell.</param>
    /// <returns>The wider range.</returns>
    internal ShapeTouched Widen(int first, int last) => new(Math.Min(First, first), Math.Max(Last, last));
}
