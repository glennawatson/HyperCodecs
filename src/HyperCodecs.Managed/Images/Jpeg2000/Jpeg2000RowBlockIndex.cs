// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Indexes nonempty JPEG 2000 code-blocks by native subband and code-block row.</summary>
internal ref struct Jpeg2000RowBlockIndex
{
    /// <summary>The shift reserving the low half of a block-row key for the row number.</summary>
    private const int BandShift = 32;

    /// <summary>The retained blocks referencing the original codewords.</summary>
    private Jpeg2000LayerBuffer<Jpeg2000RowBlockIndexEntry> _entries;

    /// <summary>Gets the complete block index in sorted order after <see cref="Sort"/>.</summary>
    internal readonly ReadOnlySpan<Jpeg2000RowBlockIndexEntry> Entries => _entries.Items;

    /// <summary>Gets sufficient scratch size for the largest split codeword segment.</summary>
    internal int SegmentScratch { readonly get; private set; }

    /// <summary>Combines a band and code-block row into a sortable key.</summary>
    /// <param name="band">The zero-based band number.</param>
    /// <param name="group">The code-block row number within the band.</param>
    /// <returns>A band-major key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong Key(int band, int group) => ((ulong)(uint)band << BandShift) | (uint)group;

    /// <summary>Recovers the band number from the combined block key.</summary>
    /// <param name="key">The packed band and row.</param>
    /// <returns>The band's index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int BandOf(ulong key) => (int)(key >> BandShift);

    /// <summary>Splits a band-relative coordinate into a code-block row and a stripe offset.</summary>
    /// <param name="row">The row measured from the band's first sample.</param>
    /// <param name="inset">The first sample's offset into the first code-block row.</param>
    /// <param name="height">The nominal height of a code-block.</param>
    /// <param name="offset">The row index within the stripe.</param>
    /// <returns>The zero-based code-block row number in the band.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GroupOf(int row, int inset, int height, out int offset)
    {
        var sample = (uint)row + (uint)inset;
        var group = sample / (uint)height;
        offset = (int)(sample - (group * (uint)height));
        return (int)group;
    }

    /// <summary>Adds one nonempty code-block without copying compressed bytes or decoding coefficients.</summary>
    /// <param name="band">The component-major subband index.</param>
    /// <param name="group">The code-block row within the band.</param>
    /// <param name="region">The block position relative to its cached row group.</param>
    /// <param name="index">The matching block entry in the packet state.</param>
    /// <param name="style">The effective code-block coding style.</param>
    /// <param name="scratch">The bytes needed to join split segments for this block.</param>
    internal void Add(int band, int group, in Jpeg2000TileBand region, int index, Jpeg2000BlockStyle style, int scratch)
    {
        _ = _entries.Append(new(Key(band, group), region, index, style));
        SegmentScratch = Math.Max(SegmentScratch, scratch);
    }

    /// <summary>Groups the indexed blocks by subband and ascending code-block row.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Sort() => _entries.Items.Sort(static (left, right) => left.Key.CompareTo(right.Key));

    /// <summary>Returns the index buffer to the pool.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Dispose() => _entries.Dispose();
}
