// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A hand-made intra macroblock.</summary>
internal sealed record Mpeg4TestIntra
{
    /// <summary>Gets the coded flags of the two chroma blocks.</summary>
    internal int Chroma { get; init; }

    /// <summary>Gets the coded flags of the four luminance blocks, the first block in bit 3.</summary>
    internal int Luma { get; init; }

    /// <summary>Gets a value indicating whether the macroblock predicts its coefficients.</summary>
    internal bool PredictDetailCoefficients { get; init; }

    /// <summary>Gets the quantiser change code, from 0 to 3, or <see langword="null"/> for none.</summary>
    internal int? QuantiserChange { get; init; }

    /// <summary>Gets a value indicating whether the blocks hold alternate rows, in an interlaced layer.</summary>
    internal bool FieldTransform { get; init; }

    /// <summary>Gets the coefficient table: <see cref="Mpeg4TestMacroblocks.IntraTable"/> or <see cref="Mpeg4TestMacroblocks.ReversibleIntraTable"/>.</summary>
    internal int Table { get; init; } = Mpeg4TestMacroblocks.IntraTable;

    /// <summary>Gets a value indicating whether blocks have a code for the constant coefficient.</summary>
    internal bool UsesConstantCode { get; init; } = true;

    /// <summary>Gets the six blocks; blocks that are not coded and not given are flat.</summary>
    internal Mpeg4TestBlock[] Blocks { get; init; } = [.. Enumerable.Repeat(Mpeg4TestBlock.Flat(0), Mpeg4TestMacroblocks.BlockCount)];
}
