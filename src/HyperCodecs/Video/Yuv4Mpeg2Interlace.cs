// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video;

/// <summary>The presentation order of the lines in each YUV4MPEG2 frame.</summary>
public enum Yuv4Mpeg2Interlace
{
    /// <summary>The source does not declare a field order.</summary>
    Unknown = 0,

    /// <summary>Each frame is a progressive picture.</summary>
    Progressive = 1,

    /// <summary>Interleaved fields are presented top field first.</summary>
    TopFieldFirst = 2,

    /// <summary>Interleaved fields are presented bottom field first.</summary>
    BottomFieldFirst = 3,
}
