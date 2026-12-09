// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Holds the symbols and the arithmetic contexts shared across text operations in one segment.</summary>
internal readonly ref struct TextStates
{
    /// <summary>Initializes a new instance of the <see cref="TextStates"/> struct.</summary>
    /// <param name="symbols">The available symbol bitmaps.</param>
    /// <param name="identifiers">The symbol identifier coder.</param>
    /// <param name="integers">The integer probability states.</param>
    /// <param name="refinements">The refinement probability states.</param>
    internal TextStates(ReadOnlySpan<SymbolBitmap> symbols, ArithmeticSymbolIdentifiers identifiers, Span<byte> integers, Span<byte> refinements)
    {
        Symbols = symbols;
        Identifiers = identifiers;
        Integers = integers;
        Refinements = refinements;
    }

    /// <summary>Gets the bitmaps available to this text operation.</summary>
    internal ReadOnlySpan<SymbolBitmap> Symbols { get; }

    /// <summary>Gets the adaptive prefix states for symbol identifiers.</summary>
    internal ArithmeticSymbolIdentifiers Identifiers { get; }

    /// <summary>Gets the adaptive probability states for arithmetic integers.</summary>
    internal Span<byte> Integers { get; }

    /// <summary>Gets the adaptive probability states for refinement pixels.</summary>
    internal Span<byte> Refinements { get; }
}
