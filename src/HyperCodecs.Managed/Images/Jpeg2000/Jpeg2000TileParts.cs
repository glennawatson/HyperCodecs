// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Indexes possibly interleaved tile-parts by tile and sequence number (T.800 A.4.2).</summary>
internal static class Jpeg2000TileParts
{
    /// <summary>Indexes the byte ranges and verifies that each tile's parts occur in sequence.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="cursor">The first SOT marker position.</param>
    /// <param name="buffers">Space for every raster tile and initial scratch for its continuations.</param>
    /// <param name="rented">Any replacement pooled storage, returned by the caller.</param>
    /// <param name="mainHeaders">The optional packed main-header runs.</param>
    /// <param name="headers">The packed header ranges indexed across all tiles.</param>
    /// <param name="token">Cancels header traversal.</param>
    /// <returns>The number of initialized extra links.</returns>
    /// <exception cref="InvalidDataException">A tile or a declared tile-part is missing.</exception>
    internal static int Index(
        ReadOnlySpan<byte> source,
        int cursor,
        scoped Jpeg2000TilePartsIndexBuffers buffers,
        ref Jpeg2000TilePartsLink[]? rented,
        scoped ref Jpeg2000PackedHeadersMainRuns mainHeaders,
        scoped ref Jpeg2000LayerBuffer<Jpeg2000PackedHeadersFragment> headers,
        CancellationToken token)
    {
        var entries = buffers.Entries;
        var links = buffers.Links;
        var physicalEnd = buffers.AllowPhysicalEnd && !Jpeg2000Header.HasEndMarker(source);
        var terminal = physicalEnd ? source.Length : source.Length - sizeof(ushort);
        entries.Clear();
        var count = 0;
        while (cursor < terminal)
        {
            if (!TryReadPart(source, ref cursor, entries, terminal, physicalEnd, token, out var part))
            {
                break;
            }

            ref Jpeg2000TilePartsEntry entry = ref entries[part.Index];
            var declared = ValidatePart(entry, part);
            var packed = entry.Packed;
            var range = new Jpeg2000TilePartsLink(part.Offset, part.Length, 0)
            {
                Packed = Jpeg2000PackedHeaders.AddPart(source, part, ref mainHeaders, ref headers, ref packed, token),
                Progression = part.Overrides.Progression,
                Abbreviated = part.Abbreviated,
            };
            var nextCount = (byte)(part.Number + 1);
            var recover = CanRecoverAtEnd(physicalEnd, part.Abbreviated, nextCount, declared);
            if (entry.Count == 0)
            {
                entry = new(range, 0, nextCount, declared, part.Overrides) { Packed = packed, CanRecoverPackets = recover };
                continue;
            }

            if (count == links.Length)
            {
                links = GrowLinks(links, ref rented);
            }

            links[count] = range;
            count++;
            entry = ConnectLink(entry, links, count) with { Count = nextCount, Declared = declared, Packed = packed, CanRecoverPackets = recover };
        }

        if (!physicalEnd)
        {
            Jpeg2000Header.ValidateEnd(source, cursor);
            mainHeaders.ValidateEnd();
            ValidateCompleted(entries, token);
        }

        return count;
    }

    /// <summary>Checks whether the physical end can omit packet data, including a later part when TNsot is zero.</summary>
    /// <param name="physicalEnd">Whether compatible decoding permits the missing end marker.</param>
    /// <param name="abbreviated">Whether the current part's packet bytes were cut short.</param>
    /// <param name="present">The number of indexed parts for this tile.</param>
    /// <param name="declared">The declared total part count, or zero when unspecified.</param>
    /// <returns>Whether packet delivery can stop after the last complete contribution.</returns>
    private static bool CanRecoverAtEnd(bool physicalEnd, bool abbreviated, byte present, byte declared) => abbreviated || (physicalEnd && present != declared);

    /// <summary>Reads the next tile header, retaining any earlier parts when the next header was physically cut.</summary>
    /// <param name="source">The complete codestream bytes.</param>
    /// <param name="cursor">The start of the next tile-part.</param>
    /// <param name="entries">The tile index to mark when a part is missing.</param>
    /// <param name="terminal">The bound of the tile-parts.</param>
    /// <param name="physicalEnd">Whether a physical end is allowed in place of EOC.</param>
    /// <param name="token">Cancels marker parsing.</param>
    /// <param name="part">The next part when its header is available.</param>
    /// <returns>Whether the part can be indexed.</returns>
    private static bool TryReadPart(
        ReadOnlySpan<byte> source,
        ref int cursor,
        Span<Jpeg2000TilePartsEntry> entries,
        int terminal,
        bool physicalEnd,
        CancellationToken token,
        out Jpeg2000HeaderTile part)
    {
        if (!physicalEnd)
        {
            part = Jpeg2000Header.ReadTilePart(source, ref cursor, entries.Length, terminal, token);
            return true;
        }

        if (Jpeg2000Header.HasCompleteTileStart(source[cursor..], entries.Length, out var tile))
        {
            try
            {
                part = Jpeg2000Header.ReadTilePart(source, ref cursor, entries.Length, terminal, true, token);
                return true;
            }
            catch (EndOfStreamException)
            {
                // Only a physically truncated header produces this result.
            }
        }

        if (tile >= 0)
        {
            entries[tile] = entries[tile] with { CanRecoverPackets = true };
        }

        part = default;
        return false;
    }

    /// <summary>Validates TPsot and reconciles nonzero TNsot declarations within the same tile.</summary>
    /// <param name="entry">This tile's indexed parts.</param>
    /// <param name="part">The next part encountered.</param>
    /// <returns>The total declared so far, or zero if none has been declared.</returns>
    /// <exception cref="InvalidDataException">The part is out of order or contradicts its tile's declared count.</exception>
    private static byte ValidatePart(in Jpeg2000TilePartsEntry entry, in Jpeg2000HeaderTile part)
    {
        if (part.Number != entry.Count
            || (entry.Declared != 0 && (part.Number >= entry.Declared || (part.DeclaredParts != 0 && part.DeclaredParts != entry.Declared))))
        {
            throw new InvalidDataException("Out-of-order or inconsistent JPEG 2000 tile-parts.");
        }

        if (part.Number != 0 && part.Overrides.Progression != 0 && entry.First.Progression == 0)
        {
            throw new InvalidDataException("JPEG 2000 tile progression changes must begin in the first tile-part.");
        }

        return part.DeclaredParts == 0 ? entry.Declared : part.DeclaredParts;
    }

    /// <summary>Appends a link to the previous part for this tile.</summary>
    /// <param name="entry">The tile's first and last indexed parts.</param>
    /// <param name="storage">The extra links initialized so far.</param>
    /// <param name="next">The one-based index of the new link.</param>
    /// <returns>The updated tile entry.</returns>
    private static Jpeg2000TilePartsEntry ConnectLink(in Jpeg2000TilePartsEntry entry, Span<Jpeg2000TilePartsLink> storage, int next)
    {
        if (entry.Tail == 0)
        {
            return entry with { First = entry.First with { Next = next }, Tail = next };
        }

        ref Jpeg2000TilePartsLink previous = ref storage[entry.Tail - 1];
        previous = previous with { Next = next };
        return entry with { Tail = next };
    }

    /// <summary>Grows the caller's pooled link table when another part does not fit.</summary>
    /// <param name="full">The current full table.</param>
    /// <param name="rented">The caller-owned pooled array when the stack table was exhausted.</param>
    /// <returns>The current array with room for at least one more link.</returns>
    private static Jpeg2000TilePartsLink[] GrowLinks(ReadOnlySpan<Jpeg2000TilePartsLink> full, ref Jpeg2000TilePartsLink[]? rented)
    {
        var larger = ArrayPool<Jpeg2000TilePartsLink>.Shared.Rent(full.Length + full.Length);
        full.CopyTo(larger);
        if (rented is not null)
        {
            ArrayPool<Jpeg2000TilePartsLink>.Shared.Return(rented);
        }

        rented = larger;
        return larger;
    }

    /// <summary>Confirms that every raster tile and every declared tile-part was indexed.</summary>
    /// <param name="entries">The tile index slots.</param>
    /// <param name="token">Cancels validation.</param>
    /// <exception cref="InvalidDataException">The codestream ends before all declared tile-parts.</exception>
    private static void ValidateCompleted(ReadOnlySpan<Jpeg2000TilePartsEntry> entries, CancellationToken token)
    {
        foreach (ref readonly Jpeg2000TilePartsEntry entry in entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry.Count == 0 || (entry.Declared != 0 && entry.Declared != entry.Count))
            {
                throw new InvalidDataException("Missing JPEG 2000 tile or declared tile-part.");
            }
        }
    }
}
