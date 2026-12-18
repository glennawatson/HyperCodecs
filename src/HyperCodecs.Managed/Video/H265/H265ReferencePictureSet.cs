// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>
/// The reference pictures the current picture can use, in the three groups reference lists are built from (8.3.2). The decoder
/// keeps one and fills it again for each picture, so deriving the set allocates nothing once the lists have grown.
/// </summary>
[DebuggerDisplay("H265ReferencePictureSet: {ShortTermCurrentBefore}, {ShortTermCurrentAfter}")]
public sealed class H265ReferencePictureSet
{
    /// <summary>Gets the short-term pictures before the current one in output order, nearest first.</summary>
    public List<H265Picture> ShortTermCurrentBefore { get; } = [];

    /// <summary>Gets the short-term pictures after the current one in output order, nearest first.</summary>
    public List<H265Picture> ShortTermCurrentAfter { get; } = [];

    /// <summary>Gets the long-term pictures.</summary>
    public List<H265Picture> LongTermCurrent { get; } = [];

    /// <summary>Empties the three groups.</summary>
    internal void Clear()
    {
        ShortTermCurrentBefore.Clear();
        ShortTermCurrentAfter.Clear();
        LongTermCurrent.Clear();
    }
}
