// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Text;
using System.Text;

namespace HyperCodecs.Images.Fits;

/// <summary>Reads tile metadata from the FITS Tiled Image Convention sections 2 and 3.</summary>
internal static class FitsTileHeader
{
    /// <summary>Locates a compressed plane, or returns null for an unsupported compression algorithm.</summary>
    /// <param name="source">The complete FITS file.</param>
    /// <param name="table">The validated binary table.</param>
    /// <param name="selection">The requested header data unit and plane.</param>
    /// <param name="token">Cancels header scanning.</param>
    /// <returns>The selected plane and its tile layout.</returns>
    /// <exception cref="InvalidDataException">The physical heap offset does not fit the table.</exception>
    internal static FitsLayout? Read(ReadOnlySpan<byte> source, FitsTileTable table, FitsImageSelection selection, CancellationToken token)
    {
        var header = source[table.HeaderOffset..table.DataOffset];
        var metadata = ReadMetadata(header, token);
        if (!Supports(metadata))
        {
            return null;
        }

        var storageLength = (metadata.Rank + metadata.Fields) * sizeof(ushort);
        const int StackIntegers = 128;
        int[]? rented = null;
        Span<int> storage = storageLength <= StackIntegers
            ? stackalloc int[StackIntegers]
            : (rented = ArrayPool<int>.Shared.Rent(storageLength));
        try
        {
            var fields = storage[..storageLength];
            fields.Clear();
            var axes = fields[..metadata.Rank];
            var tiles = fields.Slice(metadata.Rank, metadata.Rank);
            var pairs = fields[(metadata.Rank + metadata.Rank)..];
            ReadIndexed(header, axes, tiles, pairs, token);
            var information = GetInformation(axes, metadata, selection);
            var grid = FitsTileGrid.Select(axes, tiles, selection.PlaneIndex, table.Rows);
            if (metadata.Compression == FitsTileCompression.HCompress && grid.Slices != 1)
            {
                throw new InvalidDataException("FITS HCOMPRESS tiles must not span image planes.");
            }

            var columns = GetColumns(header, pairs, table.RowBytes, metadata);
            var quantization = metadata.Quantization.Resolve(columns, metadata.Type);
            var fixedBytes = table.RowBytes * table.Rows;
            var heap = HeapOffset(metadata.HeapOffset, fixedBytes, table.SupplementalBytes);
            var length = BoundedLength((long)information.Size.Width * information.Size.Height, FitsSampleStorage.Width(information.SampleType));
            var storedType = quantization.Enabled ? FitsSampleType.Int32 : metadata.Type;
            var riceBlockSize = metadata.Compression == FitsTileCompression.Rice ? FitsRiceHeader.Read(header, storedType, token) : 0;
            FitsTileLayout tiled = new(table, table.DataOffset + heap, table.SupplementalBytes - (heap - fixedBytes), metadata.Compression, riceBlockSize, columns, grid, quantization);
            return new(information, 0, length, tiled);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<int>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Checks a nonnegative image extent against addressable memory.</summary>
    /// <param name="length">The number of units.</param>
    /// <param name="width">The bytes per unit.</param>
    /// <returns>The bounded byte count.</returns>
    /// <exception cref="InvalidDataException">The extent exceeds the addressable range.</exception>
    internal static int BoundedLength(long length, int width) =>
        length <= int.MaxValue / width ? (int)length * width : throw new InvalidDataException("A FITS image extent exceeds the supported span size.");

    /// <summary>Maps image BITPIX to the equivalent uncompressed table element type.</summary>
    /// <param name="type">The image BITPIX.</param>
    /// <returns>The table type character.</returns>
    internal static byte RawElement(FitsSampleType type)
    {
        if (type == FitsSampleType.UnsignedByte)
        {
            return (byte)'B';
        }

        if (type == FitsSampleType.Int16)
        {
            return (byte)'I';
        }

        if (type == FitsSampleType.Int32)
        {
            return (byte)'J';
        }

        if (type == FitsSampleType.Int64)
        {
            return (byte)'K';
        }

        return type == FitsSampleType.Single ? (byte)'E' : (byte)'D';
    }

    /// <summary>Finds the physical heap start after the fixed rows.</summary>
    /// <param name="requested">The declared THEAP offset, or -1 when absent.</param>
    /// <param name="fixedBytes">The end of the fixed rows relative to the table.</param>
    /// <param name="supplementalBytes">The declared gap and heap length.</param>
    /// <returns>The validated heap start relative to the table.</returns>
    /// <exception cref="InvalidDataException">The supplied offset falls outside the heap and its gap.</exception>
    private static int HeapOffset(int requested, int fixedBytes, int supplementalBytes)
    {
        var heap = requested < 0 ? fixedBytes : requested;
        return heap >= fixedBytes && heap - fixedBytes <= supplementalBytes
            ? heap
            : throw new InvalidDataException("FITS THEAP is outside the binary table's supplemental data.");
    }

    /// <summary>Checks whether the primary tile codec can represent the logical sample type.</summary>
    /// <param name="metadata">The compression type and BITPIX.</param>
    /// <returns>Whether the layout can be read.</returns>
    private static bool Supports(in Metadata metadata) => metadata.Compression switch
    {
        FitsTileCompression.Rice => FitsRiceFormat.Supports(metadata.Type) || AllowsQuantization(metadata),
        FitsTileCompression.Plio => FitsPlioFormat.Supports(metadata.Type),
        FitsTileCompression.HCompress => FitsHCompressHeader.Supports(metadata.Type) || AllowsQuantization(metadata),
        _ => metadata.Compression != 0,
    };

    /// <summary>Checks whether the floating-point image may be stored as quantized integers.</summary>
    /// <param name="metadata">The original type and declared quantization.</param>
    /// <returns>True when a quantized layout can carry this sample type.</returns>
    private static bool AllowsQuantization(in Metadata metadata) =>
        metadata.Type is FitsSampleType.Single or FitsSampleType.Double && metadata.Quantization.Mode != FitsQuantizationMode.Lossless;

    /// <summary>Reads the unindexed values before sizing scratch space for the axes and columns.</summary>
    /// <param name="header">The optional table cards.</param>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The compressed-image metadata.</returns>
    /// <exception cref="InvalidDataException">A mandatory compressed-image keyword is missing.</exception>
    private static Metadata ReadMetadata(ReadOnlySpan<byte> header, CancellationToken token)
    {
        var values = new Metadata(0, 0, 0, -1, 0, FitsScaling.Identity, default);
        var offset = 0;
        while (true)
        {
            var card = FitsHeaderCards.Read(header, ref offset, token);
            var name = FitsHeaderCards.Name(card);
            if (name.SequenceEqual("END     "u8))
            {
                break;
            }

            values = ReadValue(values, name, card);
        }

        if (values.Compression == 0 || values.Quantization.Mode == FitsQuantizationMode.Unknown)
        {
            return values with { Compression = 0 };
        }

        if (values.Rank == 0 || values.Fields == 0 || values.Type == 0)
        {
            throw new InvalidDataException("Missing mandatory FITS tiled image metadata.");
        }

        return values;
    }

    /// <summary>Updates metadata for known keywords, leaving descriptive cards alone.</summary>
    /// <param name="metadata">The metadata collected so far.</param>
    /// <param name="name">The padded keyword.</param>
    /// <param name="card">The complete card.</param>
    /// <returns>The updated metadata.</returns>
    private static Metadata ReadValue(in Metadata metadata, ReadOnlySpan<byte> name, ReadOnlySpan<byte> card) =>
        name switch
        {
            _ when name.SequenceEqual("ZNAXIS  "u8) => metadata with { Rank = ReadIndex(card, FitsFraming.MaximumTileAxes) },
            _ when name.SequenceEqual("TFIELDS "u8) => metadata with { Fields = ReadIndex(card, FitsFraming.MaximumAxes) },
            _ when name.SequenceEqual("ZBITPIX "u8) => metadata with { Type = FitsSampleStorage.Parse(FitsHeaderCards.Integer(card)) },
            _ when name.SequenceEqual("THEAP   "u8) => metadata with { HeapOffset = ReadIndex(card, int.MaxValue) },
            _ when name.SequenceEqual("ZCMPTYPE"u8) => metadata with { Compression = ParseCompression(FitsHeaderCards.Quoted(card)) },
            _ when name.SequenceEqual("ZQUANTIZ"u8) => metadata with { Quantization = metadata.Quantization with { Mode = FitsTileQuantization.Parse(FitsHeaderCards.Quoted(card)) } },
            _ when name.SequenceEqual("ZDITHER0"u8) => metadata with { Quantization = metadata.Quantization with { Seed = ReadIndex(card, FitsDither.Length) } },
            _ when name.SequenceEqual("ZBLANK  "u8) => metadata with { Quantization = metadata.Quantization with { Blank = FitsQuantizedSamples.Blank(FitsHeaderCards.Integer(card)) } },
            _ when name.SequenceEqual("EXTNAME "u8) =>
                metadata with { Quantization = metadata.Quantization with { CompatibilityExtension = FitsHeaderCards.Quoted(card).SequenceEqual("COMPRESSED_IMAGE"u8) } },
            _ when name.SequenceEqual("BSCALE  "u8) => metadata with { Scaling = metadata.Scaling with { Scale = FitsHeaderCards.Real(card) } },
            _ when name.SequenceEqual("BZERO   "u8) => metadata with { Scaling = metadata.Scaling with { Zero = FitsHeaderCards.Real(card) } },
            _ when name.SequenceEqual("BLANK   "u8) => metadata with { Scaling = metadata.Scaling with { Blank = FitsHeaderCards.Integer(card) } },
            _ => metadata,
        };

    /// <summary>Recognizes the supported lossless algorithms from section 6.</summary>
    /// <param name="value">The compression keyword value.</param>
    /// <returns>The algorithm, or zero when unsupported.</returns>
    private static FitsTileCompression ParseCompression(ReadOnlySpan<byte> value) =>
        value switch
        {
            _ when value.SequenceEqual("GZIP_1"u8) => FitsTileCompression.Gzip,
            _ when value.SequenceEqual("GZIP_2"u8) => FitsTileCompression.ShuffledGzip,
            _ when value.SequenceEqual("RICE_1"u8) || value.SequenceEqual("RICE_ONE"u8) => FitsTileCompression.Rice,
            _ when value.SequenceEqual("PLIO_1"u8) => FitsTileCompression.Plio,
            _ when value.SequenceEqual("HCOMPRESS_1"u8) => FitsTileCompression.HCompress,
            _ => 0,
        };

    /// <summary>Reads indexed axis lengths, tile lengths and locations of the table description cards.</summary>
    /// <param name="header">The optional header cards.</param>
    /// <param name="axes">The indexed image extents.</param>
    /// <param name="tiles">The indexed tile extents.</param>
    /// <param name="pairs">Alternating type and format locations, indexed by column.</param>
    /// <param name="token">Cancels scanning.</param>
    private static void ReadIndexed(ReadOnlySpan<byte> header, Span<int> axes, Span<int> tiles, Span<int> pairs, CancellationToken token)
    {
        var offset = 0;
        while (true)
        {
            var card = FitsHeaderCards.Read(header, ref offset, token);
            var key = FitsHeaderCards.Name(card);
            if (key.SequenceEqual("END     "u8))
            {
                return;
            }

            var axis = Index(key, "ZNAXIS"u8, axes.Length);
            var tile = Index(key, "ZTILE"u8, tiles.Length);
            if (axis >= 0)
            {
                axes[axis] = ReadDimension(card);
            }
            else if (tile >= 0)
            {
                tiles[tile] = ReadDimension(card);
            }
            else
            {
                SetColumnOffset(key, pairs, offset);
            }
        }
    }

    /// <summary>Records the one-based byte position so zero remains the missing-card sentinel.</summary>
    /// <param name="key">The padded keyword.</param>
    /// <param name="pairs">The paired name and format slots.</param>
    /// <param name="end">The byte immediately following this card.</param>
    private static void SetColumnOffset(ReadOnlySpan<byte> key, Span<int> pairs, int end)
    {
        var count = pairs.Length / sizeof(ushort);
        var name = Index(key, "TTYPE"u8, count);
        var form = Index(key, "TFORM"u8, count);
        if (name >= 0)
        {
            pairs[name * sizeof(ushort)] = end - FitsFraming.CardBytes + 1;
        }
        else if (form >= 0)
        {
            pairs[(form * sizeof(ushort)) + 1] = end - FitsFraming.CardBytes + 1;
        }
    }

    /// <summary>Finds the descriptors by summing the widths of all preceding table fields.</summary>
    /// <param name="header">The optional header cards.</param>
    /// <param name="pairs">The indexed name and format card locations.</param>
    /// <param name="rowBytes">The declared table row width.</param>
    /// <param name="metadata">The original sample type and codec.</param>
    /// <returns>The compressed and optional fallback column descriptors.</returns>
    /// <exception cref="InvalidDataException">The table column declarations are incomplete or inconsistent.</exception>
    private static FitsTileColumns GetColumns(ReadOnlySpan<byte> header, ReadOnlySpan<int> pairs, int rowBytes, in Metadata metadata)
    {
        var result = default(FitsTileColumns);
        var offset = 0;
        for (var index = 0; index < pairs.Length; index += sizeof(ushort))
        {
            var card = pairs[index + 1] - 1;
            if (card < 0)
            {
                throw new InvalidDataException("FITS binary table is missing a TFORM card.");
            }

            var column = FitsTileColumn.Parse(FitsHeaderCards.Quoted(header.Slice(card, FitsFraming.CardBytes)), ref offset, rowBytes);
            var name = pairs[index] - 1;
            if (name >= 0)
            {
                result = SetColumn(result, column, FitsHeaderCards.Quoted(header.Slice(name, FitsFraming.CardBytes)), metadata);
            }
        }

        if (offset != rowBytes || result.Compressed.Width == 0 || (result.GzipFallback.Width != 0 && result.RawFallback.Width != 0))
        {
            throw new InvalidDataException("Invalid FITS tiled-image column layout.");
        }

        return result;
    }

    /// <summary>Associates a recognized ASCII column name with its validated descriptor.</summary>
    /// <param name="columns">The descriptors collected so far.</param>
    /// <param name="column">The candidate descriptor.</param>
    /// <param name="name">The column name.</param>
    /// <param name="metadata">The original sample type and tile codec.</param>
    /// <returns>The updated descriptors.</returns>
    private static FitsTileColumns SetColumn(in FitsTileColumns columns, FitsTileColumn column, ReadOnlySpan<byte> name, in Metadata metadata) =>
        name switch
        {
            _ when Ascii.EqualsIgnoreCase(name, "COMPRESSED_DATA"u8) =>
                columns with { Compressed = RequireColumn(column, columns.Compressed, metadata.Compression == FitsTileCompression.Plio ? (byte)'I' : (byte)'B') },
            _ when Ascii.EqualsIgnoreCase(name, "GZIP_COMPRESSED_DATA"u8) =>
                columns with { GzipFallback = RequireColumn(column, columns.GzipFallback, (byte)'B') },
            _ when Ascii.EqualsIgnoreCase(name, "UNCOMPRESSED_DATA"u8) =>
                columns with { RawFallback = RequireColumn(column, columns.RawFallback, RawElement(metadata.Type)) },
            _ when Ascii.EqualsIgnoreCase(name, "ZSCALE"u8) => columns with { Scale = RequireScalar(column, columns.Scale, column.Element is (byte)'D' or (byte)'E') },
            _ when Ascii.EqualsIgnoreCase(name, "ZZERO"u8) => columns with { Zero = RequireScalar(column, columns.Zero, column.Element is (byte)'D' or (byte)'E') },
            _ when Ascii.EqualsIgnoreCase(name, "ZBLANK"u8) => columns with { Blank = RequireScalar(column, columns.Blank, column.Element is (byte)'J' or (byte)'I' or (byte)'K' or (byte)'B') },
            _ => columns,
        };

    /// <summary>Requires a unique variable-length column containing the expected type.</summary>
    /// <param name="column">The descriptor declared in TFORM.</param>
    /// <param name="prior">Any descriptor previously bound to this name.</param>
    /// <param name="element">The expected table type character.</param>
    /// <returns>The validated descriptor.</returns>
    /// <exception cref="InvalidDataException">The tile column is repeated or has the wrong type.</exception>
    private static FitsTileColumn RequireColumn(FitsTileColumn column, FitsTileColumn prior, byte element) =>
        column.Variable && prior.Width == 0 && column.Element == element
            ? column
            : throw new InvalidDataException("A FITS tile column is repeated or has the wrong TFORM type.");

    /// <summary>Requires a single fixed value in a quantization column.</summary>
    /// <param name="column">The declared table field.</param>
    /// <param name="prior">Any previous binding for the same name.</param>
    /// <param name="correctType">Whether the type is appropriate for the scalar metadata.</param>
    /// <returns>The requested scalar field.</returns>
    /// <exception cref="InvalidDataException">The field is repeated or invalid.</exception>
    private static FitsTileColumn RequireScalar(FitsTileColumn column, FitsTileColumn prior, bool correctType) =>
        !column.Variable && column.Width != 0 && prior.Width == 0 && correctType
            ? column
            : throw new InvalidDataException("A FITS quantization column is repeated or has the wrong TFORM type.");

    /// <summary>Returns the logical image geometry after checking plane and sample bounds.</summary>
    /// <param name="axes">The complete logical image dimensions.</param>
    /// <param name="metadata">The logical sample metadata.</param>
    /// <param name="selection">The requested image plane.</param>
    /// <returns>The logical image metadata.</returns>
    /// <exception cref="InvalidDataException">A required dimension or BLANK is invalid.</exception>
    private static FitsImageInformation GetInformation(ReadOnlySpan<int> axes, in Metadata metadata, FitsImageSelection selection)
    {
        const int PlaneAxes = 2;
        if (axes.Contains(0) || (metadata.Scaling.Blank is { } blank && !FitsSampleStorage.AllowsBlank(metadata.Type, blank)))
        {
            throw new InvalidDataException("A FITS tiled image has missing dimensions or an invalid BLANK.");
        }

        var planes = 1;
        foreach (var axis in axes[Math.Min(axes.Length, PlaneAxes)..])
        {
            planes = BoundedLength(planes, axis);
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(selection.PlaneIndex, planes, nameof(selection));
        var size = new ImageSize(axes[0], axes.Length < PlaneAxes ? 1 : axes[1]);
        return new(size, metadata.Type, metadata.Scaling, selection.HeaderDataUnitIndex, planes);
    }

    /// <summary>Looks for an indexed FITS card, returning its zero-based slot.</summary>
    /// <param name="key">The padded catalog keyword.</param>
    /// <param name="prefix">The unpadded prefix.</param>
    /// <param name="count">The number of available slots.</param>
    /// <returns>The indexed position or -1 if the card does not name a slot.</returns>
    private static int Index(ReadOnlySpan<byte> key, ReadOnlySpan<byte> prefix, int count)
    {
        if (!key.StartsWith(prefix))
        {
            return -1;
        }

        var suffix = key[prefix.Length..].TrimEnd(FitsFraming.Space);
        return Utf8Parser.TryParse(suffix, out int value, out var read) && read == suffix.Length && value > 0 && value <= count ? value - 1 : -1;
    }

    /// <summary>Reads a header integer that fits a bounded nonnegative index.</summary>
    /// <param name="card">The value card.</param>
    /// <param name="limit">The maximum index.</param>
    /// <returns>The validated value.</returns>
    /// <exception cref="InvalidDataException">The integer is outside the specified bounds.</exception>
    private static int ReadIndex(ReadOnlySpan<byte> card, int limit)
    {
        var value = FitsHeaderCards.Integer(card);
        return value >= 0 && value <= limit ? (int)value : throw new InvalidDataException("FITS tiled header value is out of range.");
    }

    /// <summary>Reads a strictly positive axis or tile size.</summary>
    /// <param name="card">The dimension card.</param>
    /// <returns>The validated dimension.</returns>
    /// <exception cref="InvalidDataException">The image or tile dimension is zero.</exception>
    private static int ReadDimension(ReadOnlySpan<byte> card)
    {
        var extent = ReadIndex(card, int.MaxValue);
        return extent > 0 ? extent : throw new InvalidDataException("FITS tiled dimensions must be positive.");
    }

    /// <summary>Contains the unindexed table and compression keywords.</summary>
    /// <param name="Rank">The logical image rank.</param>
    /// <param name="Fields">The number of table columns.</param>
    /// <param name="Type">The logical image BITPIX.</param>
    /// <param name="HeapOffset">The optional heap offset, or -1.</param>
    /// <param name="Compression">The selected algorithm.</param>
    /// <param name="Scaling">The image-level calibration.</param>
    /// <param name="Quantization">The optional quantization keywords.</param>
    private readonly record struct Metadata(int Rank, int Fields, FitsSampleType Type, int HeapOffset, FitsTileCompression Compression, FitsScaling Scaling, FitsTileQuantization Quantization);
}
