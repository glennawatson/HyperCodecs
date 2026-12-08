// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The shared-dictionary encoders that <see cref="Jbig2FuzzTests"/> uses to make seed streams.</summary>
internal enum Jbig2EncoderMode
{
    /// <summary>Exact shared glyphs.</summary>
    Shared = 0,

    /// <summary>The smallest of the independent and shared encodings.</summary>
    Smallest = 1,

    /// <summary>Glyphs that may differ by a few pixels.</summary>
    Approximate = 2,

    /// <summary>Glyphs refined in the text region.</summary>
    Refined = 3,

    /// <summary>Glyphs refined in the dictionary.</summary>
    DictionaryRefined = 4,
}
