// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Selects how the run-level codes in a transform block are interpreted.</summary>
internal enum H263CoefficientMode
{
    /// <summary>Uses Table 16 and baseline inverse quantization.</summary>
    Standard = 0,

    /// <summary>Uses Table I.2 and leaves Annex I residuals unclipped for coefficient prediction.</summary>
    AdvancedIntra = 1,

    /// <summary>Tries Table 16 first and permits a retry if a run leaves the block.</summary>
    ProbeStandardInter = 2,

    /// <summary>Uses Table I.2 with ordinary inter inverse quantization.</summary>
    AlternativeInter = 3,

    /// <summary>Uses Table 16 with the Sorenson Spark version 1 escape, whose level is 7 or 11 bits.</summary>
    SorensonEscapes = 4,
}
