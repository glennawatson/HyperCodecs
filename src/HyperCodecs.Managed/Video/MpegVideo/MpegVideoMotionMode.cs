// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The prediction lattices used by a coded MPEG-2 frame macroblock.</summary>
internal enum MpegVideoMotionMode
{
    /// <summary>Uses two vectors, one for each field of the macroblock.</summary>
    Field = 1,

    /// <summary>Uses one vector for the complete frame lattice.</summary>
    Frame = 2,

    /// <summary>Uses a coded field vector and derived opposite-field vectors.</summary>
    DualPrime = 3,

    /// <summary>Uses separate vectors for the upper and lower halves of a field macroblock.</summary>
    Field16By8 = 4,
}
