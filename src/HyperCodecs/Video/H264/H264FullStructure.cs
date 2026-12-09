// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Which part of a frame a coded picture is.</summary>
internal enum H264FullStructure
{
    /// <summary>The whole frame.</summary>
    Frame = 0,

    /// <summary>The top field: the even lines of the frame.</summary>
    Top = 1,

    /// <summary>The bottom field: the odd lines of the frame.</summary>
    Bottom = 2,
}
