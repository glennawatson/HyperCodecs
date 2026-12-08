// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Questions to ask about the kind of a macroblock.</summary>
internal static class H264FullKindExtensions
{
    /// <summary>Questions to ask about a macroblock kind.</summary>
    /// <param name="kind">The kind.</param>
    extension(H264FullKind kind)
    {

        /// <summary>Checks whether a macroblock is intra coded.</summary>
        /// <returns>Whether the macroblock is coded with intra prediction, as samples or as a switching intra macroblock.</returns>
        internal bool IsIntra() => kind is >= H264FullKind.Intra4x4 and <= H264FullKind.SwitchingIntra;

        /// <summary>Checks whether a macroblock is inter coded.</summary>
        /// <returns>Whether the macroblock is predicted from other pictures.</returns>
        internal bool IsInter() => kind >= H264FullKind.Inter;

        /// <summary>Checks whether a macroblock predicts each 4x4 or 8x8 block from its own neighbours.</summary>
        /// <returns>Whether the macroblock is Intra4x4 or Intra8x8.</returns>
        internal bool HasBlockModes() => kind is H264FullKind.Intra4x4 or H264FullKind.Intra8x8;

        /// <summary>Checks whether constrained intra prediction keeps an intra macroblock from using a neighbour of this kind.</summary>
        /// <param name="current">The kind of the macroblock being predicted.</param>
        /// <returns>Whether the neighbour is inter coded, or is a switching intra macroblock next to one that is not.</returns>
        internal bool IsOffLimitsToIntra(H264FullKind current) => kind >= H264FullKind.Inter || (kind == H264FullKind.SwitchingIntra && current != H264FullKind.SwitchingIntra);
    }
}
