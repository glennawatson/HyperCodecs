// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>
/// The reference picture lists of one slice, as the picture order counts of their pictures and whether each is a long-term picture.
/// A picture keeps its instances and fills them again each time it is reused, so describing a slice allocates nothing.
/// </summary>
internal sealed class H265SliceReferences
{
    /// <summary>The most pictures a reference list holds.</summary>
    internal const int MaximumReferences = 16;

    /// <summary>Gets the order count of each picture in list 0.</summary>
    internal int[] PictureOrderCount0 { get; } = new int[MaximumReferences];

    /// <summary>Gets whether each picture in list 0 is long-term.</summary>
    internal bool[] LongTerm0 { get; } = new bool[MaximumReferences];

    /// <summary>Gets the order count of each picture in list 1.</summary>
    internal int[] PictureOrderCount1 { get; } = new int[MaximumReferences];

    /// <summary>Gets whether each picture in list 1 is long-term.</summary>
    internal bool[] LongTerm1 { get; } = new bool[MaximumReferences];

    /// <summary>Fills the instance from the two lists of a slice.</summary>
    /// <param name="list0">The pictures of list 0.</param>
    /// <param name="list1">The pictures of list 1.</param>
    internal void Set(List<H265Picture> list0, List<H265Picture> list1)
    {
        Fill(list0, PictureOrderCount0, LongTerm0);
        Fill(list1, PictureOrderCount1, LongTerm1);
    }

    /// <summary>Copies the order counts and long-term flags of a list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="pictureOrderCounts">Receives the order counts.</param>
    /// <param name="flags">Receives the long-term flags.</param>
    private static void Fill(List<H265Picture> list, int[] pictureOrderCounts, bool[] flags)
    {
        for (var index = 0; index < list.Count; index++)
        {
            pictureOrderCounts[index] = list[index].PictureOrderCount;
            flags[index] = list[index].IsLongTerm;
        }
    }
}
