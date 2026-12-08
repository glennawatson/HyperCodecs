// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Mp4;

namespace HyperCodecs.Images.Avif;

/// <summary>Decodes ordered HEIF grid tiles directly into the visible output raster.</summary>
internal static class AvifGridDecoder
{
    /// <summary>The maximum number of grid references kept on the stack.</summary>
    private const int StackCellCount = 8;

    /// <summary>Reads the HEIF grid and composites its coded tiles in raster order.</summary>
    /// <param name="source">The complete AVIF file.</param>
    /// <param name="metadata">The validated file-level metadata.</param>
    /// <param name="primary">The derived item's identifier.</param>
    /// <param name="size">The primary item's spatial dimensions.</param>
    /// <param name="destination">The packed RGBA output.</param>
    /// <param name="cancellationToken">Cancels metadata traversal or tile decoding.</param>
    /// <exception cref="InvalidDataException">The grid descriptor disagrees with the primary item.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, Mp4Box metadata, uint primary, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        var descriptor = AvifItemLocations.Find(source, metadata, primary, cancellationToken);
        var layout = ReadLayout(source, in descriptor, cancellationToken);
        if (layout.Size != size)
        {
            throw new InvalidDataException("The AVIF grid descriptor and primary item dimensions differ.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, size.RedGreenBlueAlphaByteCount, nameof(destination));
        AvifGridCell[]? rented = null;
        Span<AvifGridCell> cells = layout.Count <= StackCellCount
            ? stackalloc AvifGridCell[StackCellCount]
            : (rented = ArrayPool<AvifGridCell>.Shared.Rent(layout.Count));
        try
        {
            cells = cells[..layout.Count];
            AvifGridReferences.Read(source, metadata, primary, cells, cancellationToken);
            AvifPrimaryItem.ReadGridTypes(source, metadata, cells, cancellationToken);
            AvifItemLocations.ReadGrid(source, metadata, cells, cancellationToken);
            AvifProperties.ReadGrid(source, metadata, cells, cancellationToken);
            var tile = ReadTileSize(source, cells, cancellationToken);
            layout.ValidateTiles(tile);
            cells.Sort(static (left, right) => left.Order.CompareTo(right.Order));
            DecodeTiles(source, in layout, cells, tile, destination, cancellationToken);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<AvifGridCell>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Reads the small derived descriptor, including split extents.</summary>
    /// <param name="source">The encoded AVIF file.</param>
    /// <param name="descriptor">The grid item's location.</param>
    /// <param name="cancellationToken">Cancels extent traversal.</param>
    /// <returns>The grid dimensions and tile counts.</returns>
    /// <exception cref="InvalidDataException">The descriptor exceeds the maximum HEIF grid descriptor length.</exception>
    private static AvifGridLayout ReadLayout(ReadOnlySpan<byte> source, in AvifItemLocation descriptor, CancellationToken cancellationToken)
    {
        if (descriptor.ExtentCount == 1)
        {
            return AvifGridLayout.Read(AvifItemLocations.ReadSingle(source, in descriptor, cancellationToken));
        }

        var length = AvifItemLocations.Measure(source, in descriptor, cancellationToken);
        if ((uint)length > AvifGridLayout.MaximumPayload)
        {
            throw new InvalidDataException("The AVIF grid descriptor is too large.");
        }

        Span<byte> payload = stackalloc byte[length];
        AvifItemLocations.Copy(source, in descriptor, payload, cancellationToken);
        return AvifGridLayout.Read(payload);
    }

    /// <summary>Validates that every coded tile has the same untransformed dimensions.</summary>
    /// <param name="source">The encoded AVIF file.</param>
    /// <param name="cells">The grid references sorted by item identifier.</param>
    /// <param name="cancellationToken">Cancels tile validation.</param>
    /// <returns>The common tile dimensions.</returns>
    /// <exception cref="InvalidDataException">Tiles differ in size or are missing coded data.</exception>
    private static ImageSize ReadTileSize(ReadOnlySpan<byte> source, Span<AvifGridCell> cells, CancellationToken cancellationToken)
    {
        var tile = default(ImageSize);
        uint previousIdentifier = 0;
        var location = default(AvifItemLocation);
        foreach (ref var cell in cells)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (cell.Identifier == previousIdentifier)
            {
                cell.Location = location;
                continue;
            }

            if (!cell.Coded || cell.Location.ExtentCount == 0)
            {
                throw new InvalidDataException("The AVIF grid tile has no coded AV1 data.");
            }

            var spatial = cell.Spatial;
            var size = AvifProperties.ReadSelectedSize(source, in spatial, untransformedOnly: true);
            if (previousIdentifier != 0 && size != tile)
            {
                throw new InvalidDataException("The AVIF grid uses different tile dimensions.");
            }

            tile = size;
            previousIdentifier = cell.Identifier;
            location = cell.Location;
        }

        return tile;
    }

    /// <summary>Decodes each visible tile region without a separate raster buffer.</summary>
    /// <param name="source">The encoded AVIF file.</param>
    /// <param name="layout">The grid's output dimensions and column count.</param>
    /// <param name="cells">The validated grid references in raster order.</param>
    /// <param name="tile">The common coded tile dimensions.</param>
    /// <param name="destination">The packed RGBA output.</param>
    /// <param name="cancellationToken">Cancels tile decoding.</param>
    private static void DecodeTiles(ReadOnlySpan<byte> source, in AvifGridLayout layout, ReadOnlySpan<AvifGridCell> cells, ImageSize tile, Span<byte> destination, CancellationToken cancellationToken)
    {
        foreach (ref readonly var cell in cells)
        {
            var region = layout.Region(cell.Order, tile);
            var target = new Av1RasterTarget(tile, region.Size, layout.Size.Width);
            var location = cell.Location;
            AvifImages.DecodeItem(source, in location, in target, destination[region.Offset..], cancellationToken);
        }
    }
}
