// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The scan lines carried by a coded picture (H.262 Table 6-14).</summary>
internal enum MpegVideoPictureStructure
{
    /// <summary>Only the even-numbered rows.</summary>
    TopField = 1,

    /// <summary>Only the odd-numbered rows.</summary>
    BottomField = 2,

    /// <summary>Both fields in one coded picture.</summary>
    Frame = 3,
}
