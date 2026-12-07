// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The settings for the context transfer example.</summary>
/// <param name="Mode">The bitmap coding mode.</param>
/// <param name="Training">The number of glyphs establishing the first probabilities.</param>
/// <param name="Seed">The first glyph pattern.</param>
internal readonly record struct Jbig2DictionaryContextInputOptions(Jbig2DictionaryContextInput.Coding Mode, int Training, int Seed)
{
    /// <summary>Gets the reference layout for the second dictionary.</summary>
    internal Jbig2DictionaryContextInput.References Path { get; init; }

    /// <summary>Gets whether the refinement template is compact.</summary>
    internal bool Compact { get; init; }

    /// <summary>Gets whether the last dictionary has a trailing custom Huffman table reference.</summary>
    internal bool Custom { get; init; }

    /// <summary>Gets whether the training dictionary is stored outside the page.</summary>
    internal bool Global { get; init; }

    /// <summary>Gets whether to use the 16-pixel generic template.</summary>
    internal bool WideGeneric { get; init; }

    /// <summary>Gets whether each dictionary starts cold for an independent-renderer control.</summary>
    internal bool ResetContexts { get; init; }

    /// <summary>Gets whether the final arithmetic dictionary composes a multi-instance glyph.</summary>
    internal bool Composite { get; init; }
}
