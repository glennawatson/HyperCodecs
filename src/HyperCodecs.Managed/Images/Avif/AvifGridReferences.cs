// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Mp4;

namespace HyperCodecs.Images.Avif;

/// <summary>Reads the ordered HEIF derived-image references in the ISO BMFF item reference table.</summary>
internal static class AvifGridReferences
{
    /// <summary>The derived image reference type.</summary>
    private const uint DerivedImage = 0x64696D67;

    /// <summary>The auxiliary image reference type.</summary>
    private const uint AuxiliaryImage = 0x6175786C;

    /// <summary>Reads the referenced item identifiers and prepares a lookup index.</summary>
    /// <param name="source">The encoded AVIF bytes.</param>
    /// <param name="metadata">The validated file-level metadata.</param>
    /// <param name="primary">The derived item's identifier.</param>
    /// <param name="cells">Storage for exactly one reference per grid cell.</param>
    /// <param name="cancellationToken">Cancels reference traversal.</param>
    /// <exception cref="InvalidDataException">The grid does not have one matching derived reference list.</exception>
    /// <exception cref="NotSupportedException">The file contains auxiliary image references.</exception>
    internal static void Read(ReadOnlySpan<byte> source, Mp4Box metadata, uint primary, Span<AvifGridCell> cells, CancellationToken cancellationToken)
    {
        var table = AvifBoxes.Require(source, metadata, AvifPrimaryItem.ItemReference, cancellationToken);
        var header = new AvifFields(source[table.Start..table.End]);
        var version = header.ReadVersion();
        if (version > 1)
        {
            throw new InvalidDataException("Invalid AVIF item reference version.");
        }

        var position = table.End - header.Length;
        var found = false;
        while (position < table.End)
        {
            var box = AvifBoxes.Next(source, ref position, table.End, cancellationToken);
            if (box.Type == AuxiliaryImage)
            {
                throw new NotSupportedException("AVIF grid decoding does not support auxiliary images.");
            }

            if (box.Type == DerivedImage && ReadList(source[box.Start..box.End], version, primary, cells, found, cancellationToken))
            {
                found = true;
            }
        }

        if (!found)
        {
            throw new InvalidDataException("The AVIF grid has no derived image references.");
        }

        cells.Sort(static (left, right) => left.Identifier != right.Identifier ? left.Identifier.CompareTo(right.Identifier) : left.Order.CompareTo(right.Order));
    }

    /// <summary>Reads the exact list for the primary grid, ignoring unrelated derived items.</summary>
    /// <param name="payload">The derived-image reference box payload.</param>
    /// <param name="version">The containing reference table version.</param>
    /// <param name="primary">The requested grid item identifier.</param>
    /// <param name="cells">The references to fill in raster order.</param>
    /// <param name="found">Whether the grid already has a reference list.</param>
    /// <param name="cancellationToken">Cancels reference parsing.</param>
    /// <returns>Whether this list belongs to the grid.</returns>
    /// <exception cref="InvalidDataException">The list is duplicated, truncated or has invalid references.</exception>
    private static bool ReadList(ReadOnlySpan<byte> payload, byte version, uint primary, Span<AvifGridCell> cells, bool found, CancellationToken cancellationToken)
    {
        var reader = new AvifFields(payload);
        var width = version == 0 ? sizeof(ushort) : sizeof(uint);
        var owner = ReadIdentifier(ref reader, version);
        if (owner != primary)
        {
            return false;
        }

        if (found || reader.UInt16() != cells.Length || reader.Length != cells.Length * width)
        {
            throw new InvalidDataException("The AVIF grid has an invalid tile reference count.");
        }

        for (var index = 0; index < cells.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identifier = ReadIdentifier(ref reader, version);
            if (identifier == 0 || identifier == primary)
            {
                throw new InvalidDataException("The AVIF grid references an invalid tile identifier.");
            }

            cells[index] = new(identifier, index);
        }

        return true;
    }

    /// <summary>Reads an item identifier in the reference table's declared width.</summary>
    /// <param name="reader">The remaining reference fields.</param>
    /// <param name="version">The reference table version.</param>
    /// <returns>The referenced item identifier.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ReadIdentifier(ref AvifFields reader, byte version) => version == 0 ? reader.UInt16() : reader.UInt32();
}
