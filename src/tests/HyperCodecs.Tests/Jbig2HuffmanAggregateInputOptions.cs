// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The aggregate fixture's wire settings.</summary>
/// <param name="Instances">The number of components in the final symbol.</param>
/// <param name="Compact">Whether to use the compact refinement template.</param>
/// <param name="Custom">Whether to use the custom instance count table.</param>
/// <param name="Seed">The initial glyph phase.</param>
internal readonly record struct Jbig2HuffmanAggregateInputOptions(int Instances, bool Compact, bool Custom, int Seed)
{
    /// <summary>Gets the optional malformed field to write.</summary>
    internal Jbig2HuffmanAggregateInput.InputDefect Defect { get; init; }

    /// <summary>Gets the number of dictionaries that re-export the composite.</summary>
    internal int Reexports { get; init; }
}
