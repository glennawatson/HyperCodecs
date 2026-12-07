// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Tracks the coefficient cache slots of one subband.</summary>
/// <param name="Offset">The first cache sample.</param>
/// <param name="Length">The number of samples per slot.</param>
/// <param name="First">The first indexed block for this band.</param>
/// <param name="End">The exclusive end of the band's indexed blocks.</param>
/// <param name="Slots">The number of reserved slots for this band.</param>
internal record struct Jpeg2000BandRowCache(int Offset, int Length, int First, int End, int Slots)
{
    /// <summary>The first cached group plus one, or zero for no group.</summary>
    private int _group0;

    /// <summary>The second cached group plus one, or zero for no group.</summary>
    private int _group1;

    /// <summary>The slot to replace if neither slot has the requested row.</summary>
    private int _next;

    /// <summary>Selects the matching slot or the least recently used slot.</summary>
    /// <param name="group">The requested code-block row.</param>
    /// <returns>The slot containing or receiving the group.</returns>
    internal int SlotOf(int group)
    {
        if (Slots == 1)
        {
            return 0;
        }

        var tag = group + 1;
        var slot = _next;
        if (tag == _group0)
        {
            slot = 0;
        }
        else if (tag == _group1)
        {
            slot = 1;
        }

        _next = slot ^ 1;
        return slot;
    }

    /// <summary>Checks whether the selected slot is already decoded.</summary>
    /// <param name="slot">The chosen cache slot.</param>
    /// <param name="group">The requested code-block row.</param>
    /// <returns>Whether the cache contains the requested group.</returns>
    internal readonly bool Contains(int slot, int group) => (slot == 0 ? _group0 : _group1) == group + 1;

    /// <summary>Commits a decoded group to its slot or clears its tag after a failure.</summary>
    /// <param name="slot">The cache slot.</param>
    /// <param name="group">The decoded group, or negative one to invalidate it.</param>
    internal void Assign(int slot, int group)
    {
        if (slot == 0)
        {
            _group0 = group + 1;
        }
        else
        {
            _group1 = group + 1;
        }
    }
}
