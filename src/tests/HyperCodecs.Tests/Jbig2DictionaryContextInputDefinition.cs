// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The symbols encoded in one dictionary.</summary>
/// <param name="Count">The number of new symbols.</param>
/// <param name="Inputs">The number of imported symbols.</param>
/// <param name="Seed">The first glyph's pattern.</param>
/// <param name="Flags">The context and table selectors.</param>
/// <param name="Parent">The imported diagonal identifier for refinement.</param>
internal readonly record struct Jbig2DictionaryContextInputDefinition(int Count, int Inputs, int Seed, ushort Flags, int Parent)
{
    /// <summary>Gets the number of available identifiers after all symbols are defined.</summary>
    internal int Total => Count + Inputs;

    /// <summary>Gets whether the dictionary starts a new context lineage.</summary>
    internal bool Training { get; init; }

    /// <summary>Gets whether to compose the last glyph from a refined and an unrefined instance.</summary>
    internal bool Composite { get; init; }
}
