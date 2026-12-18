// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Mp4;

namespace HyperCodecs.Images.Avif;

/// <summary>Resolves the primary item's properties and display dimensions.</summary>
internal static class AvifProperties
{
    /// <summary>The bit that marks an eight-bit property association as essential.</summary>
    private const int Essential8 = 0x80;

    /// <summary>The bit that marks a sixteen-bit property association as essential.</summary>
    private const int Essential16 = 0x8000;

    /// <summary>The mask for the rotation's two-bit quarter-turn count.</summary>
    private const int QuarterTurnsMask = 0b11;

    /// <summary>The factor for doubling a numerator or denominator.</summary>
    private const int DoubleScale = 2;

    /// <summary>The image mirror transformation.</summary>
    private const uint Mirror = 0x696D6972;

    /// <summary>The AV1 operating point selection property.</summary>
    private const uint OperatingPoint = 0x61316F70;

    /// <summary>The AV1 image layer selection property.</summary>
    private const uint LayerSelect = 0x6C73656C;

    /// <summary>The AV1 layer indexing property.</summary>
    private const uint LayerIndex = 0x61316C78;

    /// <summary>The AV1 codec configuration property; decoding reads the mandatory sequence header in the item.</summary>
    private const uint Configuration = 0x61763143;

    /// <summary>The number and bit depth of the item's channels.</summary>
    private const uint PixelInformation = 0x70697869;

    /// <summary>The item's colour information, which does not change the packed sample layout.</summary>
    private const uint Colour = 0x636F6C72;

    /// <summary>The advisory display pixel aspect ratio.</summary>
    private const uint PixelAspectRatio = 0x70617370;

    /// <summary>The number of property boxes indexed on the stack for small grids.</summary>
    private const int StackProperties = 16;

    /// <summary>Reads the observed dimensions of the primary item after crop and rotation.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="metadata">The file-level metadata content.</param>
    /// <param name="primaryItem">The primary item identifier.</param>
    /// <param name="untransformedOnly">True if unsupported decode transformations must be rejected.</param>
    /// <param name="cancellationToken">Cancels property traversal.</param>
    /// <returns>The transformed image size in pixels.</returns>
    /// <exception cref="NotSupportedException">Decode requires an untransformed primary item without layer selection.</exception>
    internal static ImageSize ReadSize(ReadOnlySpan<byte> source, Mp4Box metadata, uint primaryItem, bool untransformedOnly, CancellationToken cancellationToken)
    {
        var properties = AvifBoxes.Require(source, metadata, AvifBoxes.ItemProperties, cancellationToken);
        var container = AvifBoxes.Require(source, properties, AvifBoxes.PropertyContainer, cancellationToken);
        var selected = default(AvifSpatialProperties);
        var position = properties.Start;
        while (position < properties.End)
        {
            var box = AvifBoxes.Next(source, ref position, properties.End, cancellationToken);
            if (box.Type == AvifBoxes.PropertyAssociation)
            {
                ReadAssociations(source, box, container, primaryItem, ref selected, cancellationToken);
            }
        }

        return ReadSelectedSize(source, in selected, untransformedOnly);
    }

    /// <summary>Reads the associated spatial properties for the grid's input tiles in one metadata pass.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="metadata">The file-level metadata content.</param>
    /// <param name="cells">The grid references sorted by item identifier.</param>
    /// <param name="cancellationToken">Cancels box traversal.</param>
    internal static void ReadGrid(ReadOnlySpan<byte> source, Mp4Box metadata, Span<AvifGridCell> cells, CancellationToken cancellationToken)
    {
        var properties = AvifBoxes.Require(source, metadata, AvifBoxes.ItemProperties, cancellationToken);
        var container = AvifBoxes.Require(source, properties, AvifBoxes.PropertyContainer, cancellationToken);
        var maximumProperties = Math.Min(Essential16 - 1, (container.End - container.Start) / Mp4Boxes.HeaderSize);
        Mp4Box[]? rented = null;
        Span<Mp4Box> entries = maximumProperties <= StackProperties ? stackalloc Mp4Box[StackProperties] : rented = ArrayPool<Mp4Box>.Shared.Rent(maximumProperties);
        try
        {
            var index = ReadPropertyIndex(source, container, entries[..maximumProperties], cancellationToken);
            var position = properties.Start;
            while (position < properties.End)
            {
                var box = AvifBoxes.Next(source, ref position, properties.End, cancellationToken);
                if (box.Type == AvifBoxes.PropertyAssociation)
                {
                    ReadGridAssociations(source, box, container, index, cells, cancellationToken);
                }
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<Mp4Box>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Checks the selected decode constraints and gets the image size.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="selected">The item's associated spatial properties.</param>
    /// <param name="untransformedOnly">Whether unsupported decoding transforms must be rejected.</param>
    /// <returns>The item's dimensions.</returns>
    /// <exception cref="NotSupportedException">The image requires an unsupported transform or essential property.</exception>
    internal static ImageSize ReadSelectedSize(ReadOnlySpan<byte> source, in AvifSpatialProperties selected, bool untransformedOnly)
    {
        if (untransformedOnly && (selected.CleanAperture.Type != 0 || selected.Rotate.Type != 0 || selected.HasDecodeConstraint))
        {
            throw new NotSupportedException("AVIF decoding does not support the required image transformation, AV1 layer selection, or essential item property.");
        }

        return ApplyTransform(source, selected);
    }

    /// <summary>Collects the spatial properties associated with the requested item.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="box">The item association table.</param>
    /// <param name="container">The indexed property container.</param>
    /// <param name="primaryItem">The primary item identifier.</param>
    /// <param name="selected">The spatial properties encountered so far.</param>
    /// <param name="cancellationToken">Cancels property traversal.</param>
    /// <exception cref="InvalidDataException">The association table is invalid.</exception>
    private static void ReadAssociations(
        ReadOnlySpan<byte> source,
        Mp4Box box,
        Mp4Box container,
        uint primaryItem,
        ref AvifSpatialProperties selected,
        CancellationToken cancellationToken)
    {
        var reader = ReadAssociationTable(source[box.Start..box.End], out var version, out var wide, out var entryCount);
        for (uint entry = 0; entry < entryCount; entry++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var itemIdentifier = version == 0 ? reader.UInt16() : reader.UInt32();
            var associations = ReadAssociationIndices(ref reader, wide);
            if (itemIdentifier == primaryItem)
            {
                ApplyAssociations(source, container, associations, wide, [], ref selected, cancellationToken);
            }
        }

        if (reader.Length != 0)
        {
            throw new InvalidDataException("Trailing data in AVIF item property associations.");
        }
    }

    /// <summary>Indexes property boxes once so grid tile associations can resolve them without rescanning.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="container">The property container.</param>
    /// <param name="entries">Space for the addressable properties.</param>
    /// <param name="cancellationToken">Cancels box traversal.</param>
    /// <returns>The populated part of the property index.</returns>
    private static ReadOnlySpan<Mp4Box> ReadPropertyIndex(scoped ReadOnlySpan<byte> source, Mp4Box container, Span<Mp4Box> entries, CancellationToken cancellationToken)
    {
        var position = container.Start;
        var count = 0;
        while (position < container.End && count < entries.Length)
        {
            entries[count] = AvifBoxes.Next(source, ref position, container.End, cancellationToken);
            count++;
        }

        return entries[..count];
    }

    /// <summary>Resolves the properties of referenced tile items while walking one association box.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="box">The association box.</param>
    /// <param name="container">The property container.</param>
    /// <param name="index">The already indexed properties.</param>
    /// <param name="cells">The tiles sorted by item identifier.</param>
    /// <param name="cancellationToken">Cancels association traversal.</param>
    /// <exception cref="InvalidDataException">The association box has trailing data.</exception>
    private static void ReadGridAssociations(
        ReadOnlySpan<byte> source,
        Mp4Box box,
        Mp4Box container,
        ReadOnlySpan<Mp4Box> index,
        Span<AvifGridCell> cells,
        CancellationToken cancellationToken)
    {
        var reader = ReadAssociationTable(source[box.Start..box.End], out var version, out var wide, out var count);
        for (var entry = 0U; entry < count; entry++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identifier = version == 0 ? reader.UInt16() : reader.UInt32();
            var associations = ReadAssociationIndices(ref reader, wide);
            var match = AvifGridCell.Find(cells, identifier);
            if (match < 0)
            {
                continue;
            }

            var selected = cells[match].Spatial;
            ApplyAssociations(source, container, associations, wide, index, ref selected, cancellationToken);
            cells[match].Spatial = selected;
        }

        if (reader.Length != 0)
        {
            throw new InvalidDataException("Trailing data in AVIF item property associations.");
        }
    }

    /// <summary>Opens a property association box and reads its version, field widths and entry count.</summary>
    /// <param name="payload">The full box payload.</param>
    /// <param name="version">Receives the version, which selects the item identifier width.</param>
    /// <param name="wide">Receives whether indices are stored as two-byte values.</param>
    /// <param name="count">Receives the entry count.</param>
    /// <returns>The remaining association fields.</returns>
    /// <exception cref="InvalidDataException">The association version or flags are invalid.</exception>
    private static AvifFields ReadAssociationTable(ReadOnlySpan<byte> payload, out byte version, out bool wide, out uint count)
    {
        var reader = new AvifFields(payload);
        version = reader.Byte();
        var highFlags = reader.UInt16();
        var flags = reader.Byte();
        if (version > 1 || highFlags != 0 || flags > 1)
        {
            throw new InvalidDataException("Invalid AVIF item property association version or flags.");
        }

        wide = flags != 0;
        count = reader.UInt32();
        return reader;
    }

    /// <summary>Bounds the packed indices of one association entry.</summary>
    /// <param name="reader">The remaining association fields.</param>
    /// <param name="wide">Whether indices occupy two bytes.</param>
    /// <returns>The packed association indices.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReadOnlySpan<byte> ReadAssociationIndices(ref AvifFields reader, bool wide) => reader.Take(reader.Byte() * (wide ? sizeof(ushort) : sizeof(byte)));

    /// <summary>Resolves the indexed properties in their association order.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="container">The indexed property container.</param>
    /// <param name="associations">The primary item's packed property indices.</param>
    /// <param name="wideIndex">True for 16-bit association entries.</param>
    /// <param name="properties">The optional grid property index.</param>
    /// <param name="selected">The spatial properties encountered so far.</param>
    /// <param name="cancellationToken">Cancels property traversal.</param>
    private static void ApplyAssociations(
        ReadOnlySpan<byte> source,
        Mp4Box container,
        ReadOnlySpan<byte> associations,
        bool wideIndex,
        ReadOnlySpan<Mp4Box> properties,
        ref AvifSpatialProperties selected,
        CancellationToken cancellationToken)
    {
        var reader = new AvifFields(associations);
        var essentialBit = wideIndex ? Essential16 : Essential8;
        var mask = essentialBit - 1;
        while (reader.Length != 0)
        {
            var association = wideIndex ? reader.UInt16() : reader.Byte();
            var index = association & mask;
            if (index == 0)
            {
                continue;
            }

            var property = properties.IsEmpty ? AvifBoxes.GetProperty(source, container, index, cancellationToken) : IndexedProperty(properties, index);
            selected = SelectSpatialProperty(property, (association & essentialBit) != 0, selected);
        }
    }

    /// <summary>Resolves a one-based property reference in the grid index.</summary>
    /// <param name="properties">The indexed property boxes.</param>
    /// <param name="index">The nonzero property reference.</param>
    /// <returns>The selected property box.</returns>
    /// <exception cref="InvalidDataException">The property reference lies outside the container.</exception>
    private static Mp4Box IndexedProperty(ReadOnlySpan<Mp4Box> properties, int index) => index <= properties.Length
        ? properties[index - 1]
        : throw new InvalidDataException("An AVIF property index lies outside the property container.");

    /// <summary>Records a property if it affects display size.</summary>
    /// <param name="box">The next associated property.</param>
    /// <param name="essential">True if the decoder must understand the property.</param>
    /// <param name="selected">The spatial properties encountered so far.</param>
    /// <returns>The selection including this property if it affects size.</returns>
    /// <exception cref="InvalidDataException">The property is duplicated or out of order.</exception>
    private static AvifSpatialProperties SelectSpatialProperty(Mp4Box box, bool essential, in AvifSpatialProperties selected) => box.Type switch
    {
        AvifBoxes.SpatialExtents when selected.SpatialExtents.Type == 0 => selected with { SpatialExtents = box },
        AvifBoxes.CleanAperture when selected.CleanAperture.Type == 0 && selected.Rotate.Type == 0 => selected with { CleanAperture = box },
        AvifBoxes.Rotate when selected.Rotate.Type == 0 => selected with { Rotate = box },
        AvifBoxes.SpatialExtents or AvifBoxes.CleanAperture or AvifBoxes.Rotate =>
            throw new InvalidDataException("Duplicate or out-of-order AVIF image property."),
        _ when PreventsDecode(box.Type, essential) => selected with { HasDecodeConstraint = true },
        _ => selected,
    };

    /// <summary>Rejects unsupported transforms and unknown essential item properties.</summary>
    /// <param name="type">The four-character property type.</param>
    /// <param name="essential">True if the item requires the property for decoding.</param>
    /// <returns>True if the current AVIF decoder cannot process the property.</returns>
    private static bool PreventsDecode(uint type, bool essential) => type is Mirror or OperatingPoint or LayerSelect or LayerIndex
        || (essential && type is not (Configuration or PixelInformation or Colour or PixelAspectRatio));

    /// <summary>Applies the selected crop and rotation to the spatial extents.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="selected">The primary item's spatial properties.</param>
    /// <returns>The display dimensions in pixels.</returns>
    /// <exception cref="InvalidDataException">The spatial extent is missing or invalid.</exception>
    private static ImageSize ApplyTransform(ReadOnlySpan<byte> source, in AvifSpatialProperties selected)
    {
        if (selected.SpatialExtents.Type == 0)
        {
            throw new InvalidDataException("The AVIF primary item has no spatial extent property.");
        }

        var spatial = AvifBoxes.UnversionedContent(source, selected.SpatialExtents);
        var reader = new AvifFields(source[spatial.Start..spatial.End]);
        var width = reader.UInt32();
        var height = reader.UInt32();
        if (reader.Length != 0 || width is 0 or > int.MaxValue || height is 0 or > int.MaxValue)
        {
            throw new InvalidDataException("Invalid AVIF image spatial extents.");
        }

        var size = new ImageSize((int)width, (int)height);
        if (selected.CleanAperture.Type != 0)
        {
            size = Crop(source[selected.CleanAperture.Start..selected.CleanAperture.End], size);
        }

        return selected.Rotate.Type == 0 ? size : Rotate(source[selected.Rotate.Start..selected.Rotate.End], size);
    }

    /// <summary>Reads an integral crop rectangle contained by the image.</summary>
    /// <param name="property">The clean aperture property payload.</param>
    /// <param name="size">The uncropped image dimensions.</param>
    /// <returns>The crop rectangle's dimensions.</returns>
    /// <exception cref="InvalidDataException">The crop box has an unexpected payload size.</exception>
    private static ImageSize Crop(ReadOnlySpan<byte> property, ImageSize size)
    {
        var reader = new AvifFields(property);
        var width = ReadWholeDimension(ref reader);
        var height = ReadWholeDimension(ref reader);
        CheckOffset(ref reader, size.Width - width);
        CheckOffset(ref reader, size.Height - height);
        return reader.Length == 0 ? new(width, height) : throw new InvalidDataException("Trailing data in AVIF clean aperture.");
    }

    /// <summary>Reads a rational dimension expressed as a whole number of pixels.</summary>
    /// <param name="reader">The remaining crop property fields.</param>
    /// <returns>The positive pixel count.</returns>
    /// <exception cref="InvalidDataException">The dimension cannot describe a whole positive pixel count.</exception>
    private static int ReadWholeDimension(ref AvifFields reader)
    {
        var numerator = reader.UInt32();
        var denominator = reader.UInt32();
        if (numerator == 0 || denominator == 0 || numerator % denominator != 0 || numerator / denominator > int.MaxValue)
        {
            throw new InvalidDataException("AVIF clean aperture dimensions must be whole, positive pixel counts.");
        }

        return (int)(numerator / denominator);
    }

    /// <summary>Checks that the crop origin is integral and that the crop remains in bounds.</summary>
    /// <param name="reader">The remaining crop property fields.</param>
    /// <param name="padding">The difference between the source and cropped dimensions.</param>
    /// <exception cref="InvalidDataException">The crop origin or bounds are invalid.</exception>
    private static void CheckOffset(ref AvifFields reader, int padding)
    {
        var numerator = unchecked((int)reader.UInt32());
        var denominator = reader.UInt32();

        // Compute the origin exactly as a fraction: crop origin = (image size - crop size) / 2 + offset.
        var originNumerator = ((long)padding * denominator) + ((long)numerator * DoubleScale);
        var originDenominator = (long)denominator * DoubleScale;
        if (denominator == 0 || originNumerator < 0 || originNumerator % originDenominator != 0 || originNumerator / originDenominator > padding)
        {
            throw new InvalidDataException("AVIF clean aperture does not describe a whole-pixel crop inside the image.");
        }
    }

    /// <summary>Swaps dimensions for odd quarter-turn rotations.</summary>
    /// <param name="property">The rotation property payload.</param>
    /// <param name="size">The dimensions before rotation.</param>
    /// <returns>The dimensions after rotation.</returns>
    /// <exception cref="InvalidDataException">The rotation field has an invalid value or length.</exception>
    private static ImageSize Rotate(ReadOnlySpan<byte> property, ImageSize size)
    {
        if (property.Length != 1 || property[0] > QuarterTurnsMask)
        {
            throw new InvalidDataException("Invalid AVIF image rotation.");
        }

        return (property[0] & 1) == 0 ? size : new(size.Height, size.Width);
    }
}
