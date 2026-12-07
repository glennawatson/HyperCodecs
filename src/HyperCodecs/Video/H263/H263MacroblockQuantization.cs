// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The quantizers and update needed to encode one macroblock.</summary>
/// <param name="PreviousLuma">The luma quantizer before this macroblock.</param>
/// <param name="Luma">The luma quantizer for this macroblock.</param>
/// <param name="UsesModifiedQuantization">Whether Annex T is signalled.</param>
internal readonly record struct H263MacroblockQuantization(int PreviousLuma, int Luma, bool UsesModifiedQuantization)
{
    /// <summary>Gets the quantizer for the two chroma blocks.</summary>
    internal int Chroma => UsesModifiedQuantization ? H263ModifiedQuantization.GetChromaQuantizer(Luma) : Luma;

    /// <summary>Gets whether this macroblock must signal a quantizer update.</summary>
    internal bool HasUpdate => PreviousLuma != Luma;
}
