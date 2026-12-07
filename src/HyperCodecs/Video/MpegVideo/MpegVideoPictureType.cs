// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Recognised MPEG picture types (H.262 Table 6-12).</summary>
internal enum MpegVideoPictureType
{
    /// <summary>Starts prediction without a reference picture.</summary>
    Intra = 1,

    /// <summary>Uses the preceding anchor picture.</summary>
    Predictive = 2,

    /// <summary>Uses the preceding or following anchor, or both.</summary>
    Bidirectional = 3,

    /// <summary>An independent MPEG-1 D-picture carrying only the constant coefficients.</summary>
    ConstantCoefficientsOnly = 4,
}
