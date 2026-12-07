// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The predicted part of a coded frame or separately coded field.</summary>
internal enum MpegVideoFieldRegion
{
    /// <summary>The macroblock belongs to a frame picture.</summary>
    Frame = 0,

    /// <summary>The complete macroblock of a separately coded field.</summary>
    Whole = 1,

    /// <summary>The upper half of a separately coded field macroblock.</summary>
    Upper = 2,

    /// <summary>The lower half of a separately coded field macroblock.</summary>
    Lower = 3,
}
