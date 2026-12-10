// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The last weighted row of a vertical pass and the sum of the rows before it. It holds spans, so it is a ref struct, not a record.</summary>
/// <param name="row">The last row's channel values.</param>
/// <param name="weight">The last row's weight.</param>
/// <param name="partial">The sum of the earlier weighted rows, or empty when this row is the only one.</param>
[DebuggerDisplay("ResampleLastRow Weight {Weight}")]
internal readonly ref struct ResampleLastRow(ReadOnlySpan<float> row, float weight, ReadOnlySpan<float> partial)
{
    /// <summary>Gets the last row's channel values.</summary>
    internal ReadOnlySpan<float> Row { get; } = row;

    /// <summary>Gets the last row's weight.</summary>
    internal float Weight { get; } = weight;

    /// <summary>Gets the sum of the earlier weighted rows, or empty when this row is the only one.</summary>
    internal ReadOnlySpan<float> Partial { get; } = partial;

    /// <summary>Splits the row into its parts.</summary>
    /// <param name="last">The last row's channel values.</param>
    /// <param name="scale">The last row's weight.</param>
    /// <param name="sum">The sum of the earlier weighted rows.</param>
    internal void Deconstruct(out ReadOnlySpan<float> last, out float scale, out ReadOnlySpan<float> sum)
    {
        last = Row;
        scale = Weight;
        sum = Partial;
    }
}
