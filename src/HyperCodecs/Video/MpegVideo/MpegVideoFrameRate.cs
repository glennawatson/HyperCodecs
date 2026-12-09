// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The base frame rates identified by an MPEG video sequence header.</summary>
public enum MpegVideoFrameRate
{
    /// <summary>No frame rate selected.</summary>
    None = 0,

    /// <summary>24000/1001 frames per second.</summary>
    FramesPerSecond24000Over1001 = 1,

    /// <summary>24 frames per second.</summary>
    FramesPerSecond24 = 2,

    /// <summary>25 frames per second.</summary>
    FramesPerSecond25 = 3,

    /// <summary>30000/1001 frames per second.</summary>
    FramesPerSecond30000Over1001 = 4,

    /// <summary>30 frames per second.</summary>
    FramesPerSecond30 = 5,

    /// <summary>50 frames per second.</summary>
    FramesPerSecond50 = 6,

    /// <summary>60000/1001 frames per second.</summary>
    FramesPerSecond60000Over1001 = 7,

    /// <summary>60 frames per second.</summary>
    FramesPerSecond60 = 8,
}
