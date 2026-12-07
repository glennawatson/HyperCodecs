// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegLs;

/// <summary>The order in which a scan carries its components.</summary>
internal enum JpegLsInterleave
{
    /// <summary>One complete component in its own scan.</summary>
    None = 0,

    /// <summary>One row per component in turn.</summary>
    Line = 1,

    /// <summary>All components of each pixel in turn.</summary>
    Sample = 2,
}
