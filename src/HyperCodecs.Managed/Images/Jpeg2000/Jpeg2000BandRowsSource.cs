// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Provides the wavelet engine with one component's dequantized coefficient rows.</summary>
/// <typeparam name="T">The native dequantization type.</typeparam>
/// <param name="store">The tile's packet data and code-block cache.</param>
/// <param name="firstBand">This component's first band within the tile-wide table.</param>
internal readonly ref struct Jpeg2000BandRowsSource<T>(Jpeg2000BandRowsTile store, int firstBand) : IJpeg2000WaveletRowSource<T>
    where T : unmanaged
{
    /// <summary>The tile's retained packets and active coefficient cache.</summary>
    private readonly Jpeg2000BandRowsTile _store = store;

    /// <inheritdoc />
    void IJpeg2000WaveletRowSource<T>.CopyBandRow(int resolution, Jpeg2000Tile.BandKind band, uint row, scoped Span<T> destination, CancellationToken token)
    {
        if (destination.IsEmpty)
        {
            return;
        }

        var orientation = band == Jpeg2000Tile.BandKind.Low ? 0 : (int)band - 1;
        Copy(firstBand + Jpeg2000Subbands.FirstBand(resolution) + orientation, row, destination, token);
    }

    /// <summary>Locates the first block at or after an indexed band-row key.</summary>
    /// <param name="entries">The blocks in ascending key order.</param>
    /// <param name="key">The target band and row.</param>
    /// <returns>The insertion index of the target.</returns>
    private static int FindFirst(ReadOnlySpan<Jpeg2000RowBlockIndexEntry> entries, ulong key)
    {
        var first = 0;
        var last = entries.Length;
        while (first < last)
        {
            var middle = first + ((last - first) >> 1);
            if (entries[middle].Key < key)
            {
                first = middle + 1;
            }
            else
            {
                last = middle;
            }
        }

        return first;
    }

    /// <summary>Loads the stripe containing the requested row and copies its coefficients.</summary>
    /// <param name="band">The component-major band index.</param>
    /// <param name="row">The absolute vertical subband coordinate.</param>
    /// <param name="destination">The wavelet's band row.</param>
    /// <param name="token">Cancels code-block decoding.</param>
    private void Copy(int band, uint row, Span<T> destination, CancellationToken token)
    {
        ref Jpeg2000BandRowCache cache = ref _store.Cache[band];
        if (cache.Length == 0)
        {
            destination.Clear();
            return;
        }

        var geometry = _store.Bands[band];
        var group = Jpeg2000RowBlockIndex.GroupOf((int)(row - geometry.Top), geometry.Inset, geometry.BlockHeight, out var offset);
        var slot = cache.SlotOf(group);
        var stripe = _store.Samples.Slice(cache.Offset + (slot * cache.Length), cache.Length);
        if (!cache.Contains(slot, group))
        {
            cache.Assign(slot, -1);
            DecodeStripe(_store.Entries[cache.First..cache.End], Jpeg2000RowBlockIndex.Key(band, group), stripe, geometry.Width, token);
            cache.Assign(slot, group);
        }

        MemoryMarshal.Cast<int, T>(stripe.Slice(offset * geometry.Width, geometry.Width)).CopyTo(destination);
    }

    /// <summary>Dequantizes the active code-blocks in one sparse row stripe.</summary>
    /// <param name="entries">The sorted blocks of one subband.</param>
    /// <param name="key">The band and requested code-block row.</param>
    /// <param name="stripe">The writable coefficient rows.</param>
    /// <param name="width">The stride of the destination.</param>
    /// <param name="token">Cancels entropy decoding.</param>
    private void DecodeStripe(ReadOnlySpan<Jpeg2000RowBlockIndexEntry> entries, ulong key, Span<int> stripe, int width, CancellationToken token)
    {
        stripe.Clear();
        for (var index = FindFirst(entries, key); index < entries.Length && entries[index].Key == key; index++)
        {
            token.ThrowIfCancellationRequested();
            _store.Codewords.Decode(entries[index], stripe, width, token);
        }
    }
}
