// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>VP9 section 6.4.3 partition tree leaves.</summary>
internal enum Vp9Partition
{
    /// <summary>Preserves the current partition.</summary>
    None = 0,

    /// <summary>Divides the partition into two rows.</summary>
    Horizontal = 1,

    /// <summary>Divides the partition into two columns.</summary>
    Vertical = 2,

    /// <summary>Divides the partition into four quadrants.</summary>
    Split = 3,
}
