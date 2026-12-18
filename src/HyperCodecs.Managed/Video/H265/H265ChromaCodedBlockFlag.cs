// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>The coded block flags of the chroma blocks of a transform tree node: one per colour component, and for 4:2:2 video a second per component for the lower block.</summary>
/// <param name="ChromaBlue0">The flag of the first Cb block.</param>
/// <param name="ChromaBlue1">The flag of the second Cb block of 4:2:2 video.</param>
/// <param name="ChromaRed0">The flag of the first Cr block.</param>
/// <param name="ChromaRed1">The flag of the second Cr block of 4:2:2 video.</param>
internal readonly record struct H265ChromaCodedBlockFlag(bool ChromaBlue0, bool ChromaBlue1, bool ChromaRed0, bool ChromaRed1)
{
    /// <summary>Gets a value indicating whether any chroma block is coded.</summary>
    internal bool Any => ChromaBlue0 || ChromaBlue1 || ChromaRed0 || ChromaRed1;

    /// <summary>Gets the flag of a block.</summary>
    /// <param name="component">1 for Cb, 2 for Cr.</param>
    /// <param name="index">0 for the first block, 1 for the second.</param>
    /// <returns>The flag.</returns>
    internal bool Of(int component, int index) => component == 1 ? Pick(ChromaBlue0, ChromaBlue1, index) : Pick(ChromaRed0, ChromaRed1, index);

    /// <summary>Picks the flag of the first or second block.</summary>
    /// <param name="first">The flag of the first block.</param>
    /// <param name="second">The flag of the second block.</param>
    /// <param name="index">0 for the first block, 1 for the second.</param>
    /// <returns>The flag.</returns>
    private static bool Pick(bool first, bool second, int index) => index == 0 ? first : second;
}
