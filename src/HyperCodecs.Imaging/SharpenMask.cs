// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The parts of an unsharp mask. It holds spans, so it is a ref struct, not a record.</summary>
/// <param name="table">The Gaussian weights.</param>
/// <param name="blurred">The working row the blur is written into.</param>
/// <param name="amount">How far each pixel moves away from the blur.</param>
[DebuggerDisplay("SharpenMask Amount {Amount}")]
internal readonly ref struct SharpenMask(ReadOnlySpan<double> table, Span<byte> blurred, float amount)
{
    /// <summary>Gets the Gaussian weights.</summary>
    internal ReadOnlySpan<double> Table { get; } = table;

    /// <summary>Gets the working row the blur is written into.</summary>
    internal Span<byte> Blurred { get; } = blurred;

    /// <summary>Gets how far each pixel moves away from the blur.</summary>
    internal float Amount { get; } = amount;

    /// <summary>Splits the mask into its parts.</summary>
    /// <param name="weights">The Gaussian weights.</param>
    /// <param name="row">The working row.</param>
    /// <param name="strength">The amount.</param>
    internal void Deconstruct(out ReadOnlySpan<double> weights, out Span<byte> row, out float strength)
    {
        weights = Table;
        row = Blurred;
        strength = Amount;
    }
}
