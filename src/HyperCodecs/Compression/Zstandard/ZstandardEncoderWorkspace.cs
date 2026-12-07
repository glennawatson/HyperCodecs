// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Owns two reusable buffers for Zstandard match finding, rented only for blocks that need them.</summary>
internal ref struct ZstandardEncoderWorkspace
{
    /// <summary>The positions indexed by a hash of four input bytes.</summary>
    private int[]? _hashSlots;

    /// <summary>The matches and literal ranges found in the current block.</summary>
    private ZstandardEncodeMatch[]? _matches;

    /// <summary>Tries to compress a block into a subspan of the final frame storage.</summary>
    /// <param name="source">An uncompressed block.</param>
    /// <param name="destination">The maximum buffer for a compressed candidate.</param>
    /// <param name="token">Cancels match finding and encoding.</param>
    /// <returns>The coded bytes, or zero if the block would not shrink.</returns>
    internal int WriteBlock(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken token)
    {
        _hashSlots ??= ArrayPool<int>.Shared.Rent(ZstandardMatchFinder.HashCount);
        _matches ??= ArrayPool<ZstandardEncodeMatch>.Shared.Rent(ZstandardFrameEncoder.MaximumBlockSize / ZstandardMatchFinder.MinimumMatch);
        return ZstandardCompressedBlockWriter.Write(source, _hashSlots.AsSpan(0, ZstandardMatchFinder.HashCount), _matches, destination, token);
    }

    /// <summary>Returns all rented match-finding storage.</summary>
    internal void Release()
    {
        if (_matches is { } matches)
        {
            ArrayPool<ZstandardEncodeMatch>.Shared.Return(matches);
            _matches = null;
        }

        if (_hashSlots is not { } hashSlots)
        {
            return;
        }

        ArrayPool<int>.Shared.Return(hashSlots);
        _hashSlots = null;
    }
}
