// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Indexes complete packet-header fragments without copying encoded bytes (T.800 A.7.4–5).</summary>
internal static class Jpeg2000PackedHeaders
{
    /// <summary>The maximum number of marker indices in a header.</summary>
    private const int SegmentCount = byte.MaxValue + 1;

    /// <summary>Collects marker payload ranges in their declared Zppm or Zppt order.</summary>
    /// <param name="source">The codestream bounded at the end of the relevant header.</param>
    /// <param name="cursor">The position of the first packed header marker.</param>
    /// <param name="code">The packed header marker type to collect.</param>
    /// <param name="part">The current tile-part number, or zero for PPM.</param>
    /// <param name="fragments">The table to append to in marker order.</param>
    /// <param name="token">Cancels header indexing.</param>
    /// <returns>The one-based indices of the first and last fragment added.</returns>
    /// <exception cref="InvalidDataException">Two markers within one header use the same index.</exception>
    internal static Jpeg2000PackedHeadersChain Collect(
        ReadOnlySpan<byte> source,
        int cursor,
        ushort code,
        byte part,
        scoped ref Jpeg2000LayerBuffer<Jpeg2000PackedHeadersFragment> fragments,
        CancellationToken token)
    {
        Span<int> indexed = stackalloc int[SegmentCount];
        indexed.Clear();
        var last = 0;
        while (cursor < source.Length)
        {
            token.ThrowIfCancellationRequested();
            var payload = Jpeg2000Header.ReadHeaderParameter(source, ref cursor, out var marker);
            if (marker != code)
            {
                continue;
            }

            var index = payload[0];
            if (indexed[index] != 0)
            {
                throw new InvalidDataException("Duplicate JPEG 2000 packed packet header index.");
            }

            indexed[index] = cursor - payload.Length - sizeof(ushort);
            last = Math.Max(last, index);
        }

        var chain = default(Jpeg2000PackedHeadersChain);
        foreach (var offset in indexed[..(last + 1)])
        {
            if (offset != 0)
            {
                var payload = Jpeg2000Header.ReadParameter(source, offset);
                var range = new Jpeg2000PackedHeadersFragment(offset + sizeof(ushort) + 1, payload.Length - 1, 0, part);
                chain = Append(ref fragments, chain, range);
            }
        }

        return chain;
    }

    /// <summary>Appends a fragment to a one-based linked range table.</summary>
    /// <param name="fragments">The current table.</param>
    /// <param name="chain">The range chain being extended.</param>
    /// <param name="fragment">The next original byte range.</param>
    /// <returns>The updated ends of the chain.</returns>
    internal static Jpeg2000PackedHeadersChain Append(scoped ref Jpeg2000LayerBuffer<Jpeg2000PackedHeadersFragment> fragments, Jpeg2000PackedHeadersChain chain, Jpeg2000PackedHeadersFragment fragment)
    {
        var index = fragments.Append(fragment) + 1;
        return Join(fragments.Items, chain, new(index, index));
    }

    /// <summary>Appends the packet headers announced by a later tile-part to the same tile.</summary>
    /// <param name="fragments">The table containing both chains.</param>
    /// <param name="first">The previously available header fragments.</param>
    /// <param name="second">The fragments announced by the new tile-part.</param>
    /// <returns>The combined chain.</returns>
    internal static Jpeg2000PackedHeadersChain Join(Span<Jpeg2000PackedHeadersFragment> fragments, Jpeg2000PackedHeadersChain first, Jpeg2000PackedHeadersChain second)
    {
        if (first.Start == 0)
        {
            return second;
        }

        ref Jpeg2000PackedHeadersFragment previous = ref fragments[first.End - 1];
        previous = previous with { Next = second.Start };
        return new(first.Start, second.End);
    }

    /// <summary>Assigns the next PPM run or extends a tile's previously announced PPT fragments.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="part">The tile-part from the next SOT in codestream order.</param>
    /// <param name="main">The remaining packed main-header runs.</param>
    /// <param name="fragments">The packet header range table.</param>
    /// <param name="tile">The PPT chain already associated with this tile.</param>
    /// <param name="token">Cancels indexing.</param>
    /// <returns>The first PPM fragment for this part, or zero when no PPM bytes apply.</returns>
    /// <exception cref="InvalidDataException">The codestream declares PPM and PPT together.</exception>
    internal static int AddPart(
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderTile part,
        scoped ref Jpeg2000PackedHeadersMainRuns main,
        scoped ref Jpeg2000LayerBuffer<Jpeg2000PackedHeadersFragment> fragments,
        ref Jpeg2000PackedHeadersChain tile,
        CancellationToken token)
    {
        if (main.UsesPackedHeaders)
        {
            if (part.PackedPackets != 0)
            {
                throw new InvalidDataException("A JPEG 2000 codestream cannot combine PPM and PPT.");
            }

            return main.Read(source, ref fragments, token);
        }

        if (part.PackedPackets != 0)
        {
            var chain = Collect(source[..(part.Offset - sizeof(ushort))], part.PackedPackets, Jpeg2000Header.TilePackedPackets, part.Number, ref fragments, token);
            tile = Join(fragments.Items, tile, chain);
        }

        return 0;
    }
}
