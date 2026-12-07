// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Identifies how the suffix of a Huffman code changes its base value.</summary>
internal enum HuffmanLineKind
{
    /// <summary>The suffix is added to the base.</summary>
    Increasing = 0,

    /// <summary>The suffix is subtracted from the base.</summary>
    LowerRange = 1,

    /// <summary>The prefix signals an out-of-band event instead of a number.</summary>
    OutOfBand = 2,
}
