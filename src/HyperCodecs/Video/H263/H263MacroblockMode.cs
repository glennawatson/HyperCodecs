// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The baseline H.263 macroblock modes in Table 9, plus the two non-coding cases.</summary>
internal enum H263MacroblockMode
{
    /// <summary>A predicted macroblock that retains the quantizer.</summary>
    Inter = 0,

    /// <summary>A predicted macroblock carrying a quantizer change.</summary>
    InterWithQuantizer = 1,

    /// <summary>A predicted macroblock carrying one motion vector per luma block.</summary>
    InterWithFourVectors = 2,

    /// <summary>An independent macroblock that retains the quantizer.</summary>
    Intra = 3,

    /// <summary>An independent macroblock carrying a quantizer change.</summary>
    IntraWithQuantizer = 4,

    /// <summary>A predicted macroblock with four motion vectors and a quantizer change.</summary>
    InterWithFourVectorsAndQuantizer = 5,

    /// <summary>A prediction with zero motion and no residual coefficients.</summary>
    Skipped = 6,

    /// <summary>An alignment codeword that carries no pixels.</summary>
    Stuffing = 7,
}
