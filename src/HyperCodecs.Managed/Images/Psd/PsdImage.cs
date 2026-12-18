// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Psd;

/// <summary>Decodes the flattened composite saved in an Adobe PSD or PSB document.</summary>
internal static class PsdImage
{
    /// <summary>Decodes the saved composite without parsing or rendering individual layers.</summary>
    /// <param name="source">The encoded Photoshop document.</param>
    /// <param name="destination">The destination for straight-alpha RGBA8 pixels.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is smaller than the packed raster.</exception>
    /// <exception cref="NotSupportedException">The source has no standard red-green-blue colour interpretation.</exception>
    internal static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var header = PsdHeader.Read(source.Span, cancellationToken);
        var size = header.Size;
        var byteCount = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, byteCount, nameof(destination));

        if (header.Color == PsdColor.Multichannel)
        {
            throw new NotSupportedException("A Photoshop multichannel image has no standard RGB colour interpretation.");
        }

        var composite = ReadComposite(source, header, cancellationToken);
        PsdRaster.Decode(composite, destination[..byteCount], cancellationToken);
        return size;
    }

    /// <summary>Locates the saved composite and determines its alpha mode.</summary>
    /// <param name="source">The encoded Photoshop document.</param>
    /// <param name="header">The validated file header.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The composite layout and payload.</returns>
    /// <exception cref="NotSupportedException">The document has no saved composite.</exception>
    private static PsdComposite ReadComposite(ReadOnlyMemory<byte> source, in PsdHeader header, CancellationToken cancellationToken)
    {
        var remaining = source.Span[PsdHeader.Length..];
        var colorData = PsdSections.Read(ref remaining, large: false);
        var palette = ReadPalette(source, header.Color, colorData.Length);
        var resources = PsdResources.Read(PsdSections.Read(ref remaining, large: false), cancellationToken);
        var layers = PsdSections.Read(ref remaining, header.Large);
        if (!resources.HasMergedImage || remaining.IsEmpty)
        {
            throw new NotSupportedException("The Photoshop document has no saved composite.");
        }

        var transparency = ReadTransparency(header, layers, resources, cancellationToken);
        var compression = ReadCompression(ref remaining, header.Depth);
        return new(
            header,
            source[^remaining.Length..],
            palette,
            compression,
            transparency != PsdLayerTransparency.Opaque,
            transparency == PsdLayerTransparency.Merged && header.Color != PsdColor.Duotone,
            resources.TransparentIndex);
    }

    /// <summary>Views the indexed palette when specified by the colour mode.</summary>
    /// <param name="source">The encoded Photoshop file.</param>
    /// <param name="color">The source colour mode.</param>
    /// <param name="length">The length declared for the colour mode section.</param>
    /// <returns>The stored palette, or empty for other modes.</returns>
    /// <exception cref="InvalidDataException">The indexed palette is missing or incomplete.</exception>
    private static ReadOnlyMemory<byte> ReadPalette(ReadOnlyMemory<byte> source, PsdColor color, int length)
    {
        if (color != PsdColor.Indexed)
        {
            return default;
        }

        if (length != PsdPixels.PaletteLength)
        {
            throw new InvalidDataException("An indexed Photoshop document requires a 256-entry palette.");
        }

        return source.Slice(PsdHeader.Length + sizeof(uint), length);
    }

    /// <summary>Distinguishes a merged alpha plane from a saved extra channel.</summary>
    /// <param name="header">The composite plane layout.</param>
    /// <param name="layers">The layer and mask section.</param>
    /// <param name="resources">The composite resources.</param>
    /// <param name="cancellationToken">Cancels layer tag reading.</param>
    /// <returns>The merged alpha mode, if any.</returns>
    private static PsdLayerTransparency ReadTransparency(in PsdHeader header, ReadOnlySpan<byte> layers, PsdResources resources, CancellationToken cancellationToken)
    {
        if (header.Channels == header.ColorChannels || header.Color is PsdColor.Bitmap or PsdColor.Indexed)
        {
            return PsdLayerTransparency.Opaque;
        }

        var transparency = PsdLayers.ReadTransparency(layers, header.Large, cancellationToken);
        return transparency == PsdLayerTransparency.Unspecified && resources.HasNamedChannels
            ? PsdLayerTransparency.Opaque
            : transparency;
    }

    /// <summary>Reads the composite compression identifier.</summary>
    /// <param name="source">The remaining composite bytes.</param>
    /// <param name="depth">The bits per sample.</param>
    /// <returns>The checked compression mode.</returns>
    /// <exception cref="InvalidDataException">The composite compression is invalid for the sample depth.</exception>
    private static PsdCompression ReadCompression(ref ReadOnlySpan<byte> source, int depth)
    {
        var mode = (PsdCompression)BinaryPrimitives.ReadUInt16BigEndian(PsdSections.Take(ref source, sizeof(ushort)));
        return mode switch
        {
            PsdCompression.Raw or PsdCompression.PackBits or PsdCompression.Zip => mode,
            PsdCompression.ZipPrediction when depth != 1 => mode,
            PsdCompression.ZipPrediction => throw new InvalidDataException("Photoshop ZIP prediction requires at least eight bits per sample."),
            _ => throw new InvalidDataException("Invalid Photoshop composite compression."),
        };
    }
}
