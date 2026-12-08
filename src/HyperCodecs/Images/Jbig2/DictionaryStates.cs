// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The template and arithmetic contexts retained while decoding a symbol dictionary.</summary>
internal readonly ref struct DictionaryStates
{
    /// <summary>Initializes a new instance of the <see cref="DictionaryStates"/> struct.</summary>
    /// <param name="identifiers">The symbol identifier coder.</param>
    /// <param name="integers">The arithmetic integer states.</param>
    /// <param name="generic">The arithmetic generic bitmap states.</param>
    /// <param name="refinement">The arithmetic refinement states.</param>
    /// <param name="template">The generic template's coordinate offsets.</param>
    internal DictionaryStates(ArithmeticSymbolIdentifiers identifiers, Span<byte> integers, Span<byte> generic, Span<byte> refinement, ReadOnlySpan<short> template)
    {
        Identifiers = identifiers;
        Integers = integers;
        Generic = generic;
        Refinement = refinement;
        Template = template;
    }

    /// <summary>Gets the symbol identifier coder.</summary>
    internal ArithmeticSymbolIdentifiers Identifiers { get; }

    /// <summary>Gets the states for arithmetic integers.</summary>
    internal Span<byte> Integers { get; }

    /// <summary>Gets the states for direct bitmap coding.</summary>
    internal Span<byte> Generic { get; }

    /// <summary>Gets the states for refinement bitmap coding.</summary>
    internal Span<byte> Refinement { get; }

    /// <summary>Gets the prepared generic template offsets.</summary>
    internal ReadOnlySpan<short> Template { get; }

    /// <summary>Exposes the states shared by all text aggregations and single-symbol refinements.</summary>
    /// <param name="symbols">All imported and decoded symbols so far.</param>
    /// <returns>The text decoder's current input and arithmetic states.</returns>
    internal TextStates ForText(ReadOnlySpan<SymbolBitmap> symbols) => new(symbols, Identifiers, Integers, Refinement);
}
