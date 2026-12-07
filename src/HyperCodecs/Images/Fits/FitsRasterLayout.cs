// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>Locates an image plane without reading unrelated array pixels.</summary>
internal static class FitsRasterLayout
{
    /// <summary>Finds an explicitly selected plane or the first nonempty supported array.</summary>
    /// <param name="source">The FITS file.</param>
    /// <param name="selection">The desired HDU and plane, or null for the default.</param>
    /// <param name="cancellationToken">Cancels header scanning.</param>
    /// <returns>The selected plane's extent and metadata.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The selected HDU or plane index is outside the file.</exception>
    /// <exception cref="NotSupportedException">No supported image array was found.</exception>
    internal static FitsLayout Find(ReadOnlySpan<byte> source, FitsImageSelection? selection, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (selection is { } requested)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(requested.HduIndex, nameof(selection));
            ArgumentOutOfRangeException.ThrowIfNegative(requested.PlaneIndex, nameof(selection));
        }

        var offset = 0;
        var index = 0;
        do
        {
            var hdu = FitsHeader.Read(source, offset, cancellationToken);
            var layout = TrySelect(source, hdu, index, selection, cancellationToken);
            if (layout is { } selected)
            {
                return selected;
            }

            offset = hdu.NextOffset;
            index++;
        }
        while (offset < source.Length);

        if (selection is not null)
        {
            throw new ArgumentOutOfRangeException(nameof(selection), "The FITS HDU index is outside the file.");
        }

        throw new NotSupportedException("The FITS file contains no supported image array.");
    }

    /// <summary>Checks whether the current HDU can satisfy the requested plane.</summary>
    /// <param name="source">The FITS file.</param>
    /// <param name="hdu">The current HDU.</param>
    /// <param name="index">The current HDU index.</param>
    /// <param name="selection">The optional explicit selection.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The selected layout, or null to continue scanning.</returns>
    private static FitsLayout? TrySelect(ReadOnlySpan<byte> source, in FitsHdu hdu, int index, FitsImageSelection? selection, CancellationToken token)
    {
        if (selection is { } requested && requested.HduIndex != index)
        {
            return null;
        }

        var plane = selection?.PlaneIndex ?? 0;
        if (hdu.Table is { } table && FitsTileHeader.Read(source, table, new(index, plane), token) is { } tiled)
        {
            return tiled;
        }

        return selection is not null || hdu.HasImage ? Select(hdu, index, plane) : null;
    }

    /// <summary>Computes the exact bounds of one two-dimensional plane.</summary>
    /// <param name="hdu">The framed HDU.</param>
    /// <param name="index">The current HDU index.</param>
    /// <param name="plane">The requested zero-based plane.</param>
    /// <returns>The selected image extent and metadata.</returns>
    /// <exception cref="NotSupportedException">The selected HDU is not a supported image array.</exception>
    private static FitsLayout Select(in FitsHdu hdu, int index, int plane)
    {
        if (!hdu.HasImage)
        {
            throw new NotSupportedException("The selected HDU is not a supported image array.");
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((long)plane, hdu.Shape.Planes, nameof(plane));

        // The HDU parser bounded the complete nonempty array by the supplied source span.
        var size = new ImageSize((int)hdu.Shape.Width, (int)hdu.Shape.Height);
        var length = size.Width * size.Height * FitsSampleStorage.Width(hdu.Type);
        var info = new FitsImageInfo(size, hdu.Type, hdu.Scaling, index, (int)hdu.Shape.Planes);
        return new(info, hdu.Offset + (plane * length), length, null);
    }
}
