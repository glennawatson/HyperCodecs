// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Selects whether and where to encode the original bitmaps of substituted glyphs.</summary>
internal enum SharedBilevelRefinement
{
    /// <summary>Does not refine the selected representatives.</summary>
    None = 0,

    /// <summary>Preserves each substitution in the text region itself.</summary>
    Text = 1,

    /// <summary>Preserves each substituted glyph once in a separate dictionary.</summary>
    Dictionary = 2,
}
