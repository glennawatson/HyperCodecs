// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>Locates an image plane without reading unrelated array pixels.</summary>
internal static class FitsRasterLayout
{
    /// <summary>Finds an explicitly selected plane or the first nonempty supported array.</summary>
    /// <param name="source">The FITS file.</param>
    /// <param name="selection">The desired header data unit and plane, or null for the default.</param>
    /// <param name="cancellationToken">Cancels header scanning.</param>
    /// <returns>The selected plane's extent and metadata.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The selected header data unit or plane index is outside the file.</exception>
    /// <exception cref="NotSupportedException">No supported image array was found.</exception>
    internal static FitsLayout Find(ReadOnlySpan<byte> source, FitsImageSelection? selection, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (selection is { } requested)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(requested.HeaderDataUnitIndex, nameof(selection));
            ArgumentOutOfRangeException.ThrowIfNegative(requested.PlaneIndex, nameof(selection));
        }

        var offset = 0;
        var index = 0;
        do
        {
            var headerDataUnit = FitsHeader.Read(source, offset, cancellationToken);
            var layout = TrySelect(source, headerDataUnit, index, selection, cancellationToken);
            if (layout is { } selected)
            {
                return selected;
            }

            offset = headerDataUnit.NextOffset;
            index++;
        }
        while (offset < source.Length);

        if (selection is not null)
        {
            throw new ArgumentOutOfRangeException(nameof(selection), "The FITS HDU index is outside the file.");
        }

        throw new NotSupportedException("The FITS file contains no supported image array.");
    }

    /// <summary>Checks whether the current header data unit can satisfy the requested plane.</summary>
    /// <param name="source">The FITS file.</param>
    /// <param name="headerDataUnit">The current header data unit.</param>
    /// <param name="index">The current header data unit index.</param>
    /// <param name="selection">The optional explicit selection.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The selected layout, or null to continue scanning.</returns>
    private static FitsLayout? TrySelect(ReadOnlySpan<byte> source, in FitsHeaderDataUnit headerDataUnit, int index, FitsImageSelection? selection, CancellationToken token)
    {
        if (selection is { } requested && requested.HeaderDataUnitIndex != index)
        {
            return null;
        }

        var plane = selection?.PlaneIndex ?? 0;
        if (headerDataUnit.Table is { } table && FitsTileHeader.Read(source, table, new(index, plane), token) is { } tiled)
        {
            return tiled;
        }

        return selection is not null || headerDataUnit.HasImage ? Select(headerDataUnit, index, plane) : null;
    }

    /// <summary>Computes the exact bounds of one two-dimensional plane.</summary>
    /// <param name="headerDataUnit">The framed header data unit.</param>
    /// <param name="index">The current header data unit index.</param>
    /// <param name="plane">The requested zero-based plane.</param>
    /// <returns>The selected image extent and metadata.</returns>
    /// <exception cref="NotSupportedException">The selected header data unit is not a supported image array.</exception>
    private static FitsLayout Select(in FitsHeaderDataUnit headerDataUnit, int index, int plane)
    {
        if (!headerDataUnit.HasImage)
        {
            throw new NotSupportedException("The selected HDU is not a supported image array.");
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((long)plane, headerDataUnit.Shape.Planes, nameof(plane));

        // The header data unit parser bounded the complete nonempty array by the supplied source span.
        var size = new ImageSize((int)headerDataUnit.Shape.Width, (int)headerDataUnit.Shape.Height);
        var length = size.Width * size.Height * FitsSampleStorage.Width(headerDataUnit.Type);
        var information = new FitsImageInformation(size, headerDataUnit.Type, headerDataUnit.Scaling, index, (int)headerDataUnit.Shape.Planes);
        return new(information, headerDataUnit.Offset + (plane * length), length, null);
    }
}
