// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Selects how the encoder uses H.263 Annex F overlapped motion prediction.</summary>
public enum H263AdvancedPredictionMode
{
    /// <summary>Do not enable Annex F.</summary>
    Disabled = 0,

    /// <summary>Search for one motion vector for each inter macroblock.</summary>
    MacroblockVectors = 1,

    /// <summary>Search for a separate motion vector for each 8x8 luma block.</summary>
    BlockVectors = 2,
}
