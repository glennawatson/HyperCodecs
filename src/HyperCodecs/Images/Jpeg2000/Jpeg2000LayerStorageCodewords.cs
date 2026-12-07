// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads indexed codewords without taking ownership of the packet buffers.</summary>
/// <param name="source">The original codestream.</param>
/// <param name="blocks">The persistent block headers.</param>
/// <param name="ranges">The codeword fragment ranges.</param>
/// <param name="scratch">Space to join one discontiguous codeword segment.</param>
internal readonly ref struct Jpeg2000LayerStorageCodewords(
    ReadOnlySpan<byte> source,
    ReadOnlySpan<Jpeg2000LayerStorageBlock> blocks,
    ReadOnlySpan<Jpeg2000BlockSegmentsPiece> ranges,
    Span<byte> scratch)
{
    /// <summary>The original encoded bytes.</summary>
    private readonly ReadOnlySpan<byte> _source = source;

    /// <summary>The cumulative block headers.</summary>
    private readonly ReadOnlySpan<Jpeg2000LayerStorageBlock> _blocks = blocks;

    /// <summary>The fragment ranges in packet state.</summary>
    private readonly ReadOnlySpan<Jpeg2000BlockSegmentsPiece> _ranges = ranges;

    /// <summary>The reusable segment join workspace.</summary>
    private readonly Span<byte> _scratch = scratch;

    /// <summary>Dequantizes one code-block into its cache-relative destination.</summary>
    /// <param name="entry">The indexed block and output rectangle.</param>
    /// <param name="samples">The band's active code-block row.</param>
    /// <param name="stride">The distance between cache rows.</param>
    /// <param name="token">Cancels entropy decoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Decode(in Jpeg2000RowBlockIndexEntry entry, Span<int> samples, int stride, CancellationToken token)
    {
        ref readonly Jpeg2000LayerStorageBlock block = ref _blocks[entry.Index];
        var segment = new Jpeg2000BlockSegments(_source, _ranges, _scratch[..block.Scratch], block.First);
        Jpeg2000Block.Decode(ref segment, new(0, 0, block.Passes, block.Planes), entry.Region, samples, stride, entry.Style, token);
    }
}
