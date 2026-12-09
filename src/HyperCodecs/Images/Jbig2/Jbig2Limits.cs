// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The work limits that stop a damaged declaration from driving an unbounded decode.</summary>
/// <remarks>Arithmetic data can code very large blank areas in a few bytes, so declared sizes are bounded by what a page can use.</remarks>
internal static class Jbig2Limits
{
    /// <summary>The most pixels one symbol or collective symbol bitmap may declare.</summary>
    internal const long MaximumSymbolPixels = 1L << 24;

    /// <summary>The most symbols one dictionary may declare, including its imports.</summary>
    internal const int MaximumDictionarySymbols = 1 << 20;

    /// <summary>The most pixels one pattern dictionary's collective bitmap may declare.</summary>
    internal const long MaximumPatternPixels = 1L << 26;

    /// <summary>The fewest text instances a region may declare regardless of its area.</summary>
    internal const long MinimumInstanceLimit = 1L << 16;

    /// <summary>The number of halftone grid cells allowed for each pixel of the region.</summary>
    internal const long GridCellsPerPixel = 16;
}
