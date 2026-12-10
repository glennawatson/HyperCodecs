// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// The colour errors carried into the current row and the next, one entry per pixel with one of margin at each end. An entry holds
/// red, green, blue and an unused lane in 1/256ths of a channel step, in one 16-byte vector, so passing an error to a neighbour is one vector add.
/// </summary>
[DebuggerDisplay("RemapErrors")]
internal readonly ref struct RemapErrors
{
    /// <summary>Initializes a new instance of the <see cref="RemapErrors"/> struct.</summary>
    /// <param name="current">The current row's errors.</param>
    /// <param name="next">The next row's errors.</param>
    internal RemapErrors(Span<Vector128<int>> current, Span<Vector128<int>> next)
    {
        Current = current;
        Next = next;
    }

    /// <summary>Gets the current row's errors.</summary>
    internal Span<Vector128<int>> Current { get; }

    /// <summary>Gets the next row's errors.</summary>
    internal Span<Vector128<int>> Next { get; }
}
