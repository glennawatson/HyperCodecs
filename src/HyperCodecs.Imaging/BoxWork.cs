// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A box and the working memory of one box pass. It holds spans, so it is a ref struct, not a record.</summary>
/// <param name="reach">The box.</param>
/// <param name="kept">How many original rows are kept.</param>
/// <param name="originals">The kept original rows.</param>
/// <param name="sums">The column totals followed by one row of sums.</param>
/// <param name="columnScales">One over the pixels each column's box covers.</param>
[DebuggerDisplay("BoxWork Reach {Reach}, Kept {Kept}")]
internal readonly ref struct BoxWork(BoxReach reach, int kept, Span<byte> originals, Span<int> sums, ReadOnlySpan<float> columnScales)
{
    /// <summary>Gets the box.</summary>
    internal BoxReach Reach { get; } = reach;

    /// <summary>Gets how many original rows are kept.</summary>
    internal int Kept { get; } = kept;

    /// <summary>Gets the kept original rows.</summary>
    internal Span<byte> Originals { get; } = originals;

    /// <summary>Gets the column totals followed by one row of sums.</summary>
    internal Span<int> Sums { get; } = sums;

    /// <summary>Gets one over the pixels each column's box covers.</summary>
    internal ReadOnlySpan<float> ColumnScales { get; } = columnScales;
}
