// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>What kind of macroblock a macroblock of the picture being decoded is, as far as its neighbours care.</summary>
internal enum H264FullKind
{
    /// <summary>The macroblock has not been decoded.</summary>
    NotDecoded = 0,

    /// <summary>Intra prediction of 4x4 blocks.</summary>
    Intra4x4 = 1,

    /// <summary>Intra prediction of 8x8 blocks.</summary>
    Intra8x8 = 2,

    /// <summary>Intra prediction of the whole macroblock.</summary>
    Intra16x16 = 3,

    /// <summary>Samples coded as they are.</summary>
    PulseCodeModulation = 4,

    /// <summary>A macroblock of an SI slice that is predicted from its neighbours and coded in the switching way.</summary>
    SwitchingIntra = 5,

    /// <summary>Inter prediction with motion vectors and coded residual or none.</summary>
    Inter = 6,

    /// <summary>A P_Skip or B_Skip macroblock.</summary>
    Skip = 7,

    /// <summary>A B_Direct_16x16 macroblock.</summary>
    Direct16x16 = 8,
}
