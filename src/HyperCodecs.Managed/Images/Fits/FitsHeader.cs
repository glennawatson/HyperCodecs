// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Fits;

/// <summary>Reads FITS header data unit framing from sections 3, 4, 6, and 7.</summary>
internal static class FitsHeader
{
    /// <summary>The least element count that cannot be stored in a source span.</summary>
    private const long TooManyElements = (long)int.MaxValue + 1;

    /// <summary>The minimum dimension count of a random-groups primary.</summary>
    private const int MinimumRandomGroupsAxes = 2;

    /// <summary>Reads one primary or extension header and validates its data extent.</summary>
    /// <param name="source">The complete file.</param>
    /// <param name="start">The block-aligned header data unit offset.</param>
    /// <param name="cancellationToken">Cancels header scanning.</param>
    /// <returns>The framed header data unit.</returns>
    /// <exception cref="InvalidDataException">The header or data extent is invalid.</exception>
    internal static FitsHeaderDataUnit Read(ReadOnlySpan<byte> source, int start, CancellationToken cancellationToken)
    {
        var offset = start;
        var first = FitsHeaderCards.Read(source, ref offset, cancellationToken);
        var kind = ReadKind(first, start == 0);
        var image = kind is FitsHeaderDataUnitKind.Primary or FitsHeaderDataUnitKind.Image;
        var type = FitsSampleStorage.Parse(FitsHeaderCards.RequireInteger(source, ref offset, "BITPIX  "u8, cancellationToken));
        var rank = FitsHeaderCards.RequireInteger(source, ref offset, "NAXIS   "u8, cancellationToken);
        if (rank is < 0 or > FitsFraming.MaximumAxes)
        {
            throw new InvalidDataException("FITS NAXIS is outside the allowed range.");
        }

        var shape = ReadShape(source, ref offset, (int)rank, cancellationToken);
        var tableHeaderStart = offset + (sizeof(ushort) * FitsFraming.CardBytes);
        var values = ReadValues(source, ref offset, kind, type, cancellationToken);
        var dataOffset = GetDataOffset(source, start, offset);
        var nextOffset = GetNextOffset(source, dataOffset, rank, shape, type, values, image);
        var table = values.TiledImage ? GetTileTable(tableHeaderStart, dataOffset, rank, shape, type, values) : (FitsTileTable?)null;
        return new(shape, type, values.Scaling, dataOffset, nextOffset, image && !values.RandomGroups && shape.Elements > 0, table);
    }

    /// <summary>Reads and classifies the first mandatory FITS card.</summary>
    /// <param name="card">The first card of the header data unit.</param>
    /// <param name="primary">Whether the header data unit is at the start of the file.</param>
    /// <returns>The header data unit classification.</returns>
    /// <exception cref="InvalidDataException">The required header data unit declaration is missing.</exception>
    private static FitsHeaderDataUnitKind ReadKind(ReadOnlySpan<byte> card, bool primary)
    {
        var keyword = FitsHeaderCards.Name(card);
        if (primary && keyword.SequenceEqual("SIMPLE  "u8) && FitsHeaderCards.Logical(card))
        {
            return FitsHeaderDataUnitKind.Primary;
        }

        if (!primary && keyword.SequenceEqual("XTENSION"u8))
        {
            var name = FitsHeaderCards.Quoted(card);
            return name switch
            {
                _ when name.SequenceEqual("IMAGE"u8) || name.SequenceEqual("IUEIMAGE"u8) => FitsHeaderDataUnitKind.Image,
                _ when name.SequenceEqual("BINTABLE"u8) => FitsHeaderDataUnitKind.Table,
                _ => FitsHeaderDataUnitKind.Other,
            };
        }

        throw new InvalidDataException("Missing FITS SIMPLE or XTENSION declaration.");
    }

    /// <summary>Reads axes and bounds their products without losing a later zero factor.</summary>
    /// <param name="source">The complete file.</param>
    /// <param name="offset">The current offset to advance.</param>
    /// <param name="rank">The number of axes.</param>
    /// <param name="cancellationToken">Cancels axis scanning.</param>
    /// <returns>The dimensions and bounded products.</returns>
    private static FitsShape ReadShape(ReadOnlySpan<byte> source, ref int offset, int rank, CancellationToken cancellationToken)
    {
        const int HeightAxis = 2;
        long width = 0;
        long height = 1;
        long planes = 1;
        long tail = 1;
        for (var axis = 1; axis <= rank; axis++)
        {
            var extent = FitsHeaderCards.AxisLength(FitsHeaderCards.Read(source, ref offset, cancellationToken), axis);
            if (axis == 1)
            {
                width = extent;
                continue;
            }

            tail = Multiply(tail, extent);
            if (axis == HeightAxis)
            {
                height = extent;
            }
            else
            {
                planes = Multiply(planes, extent);
            }
        }

        return new(width, height, planes, tail, Multiply(width, tail));
    }

    /// <summary>Reads required extension counts and any image calibration up to END.</summary>
    /// <param name="source">The complete file.</param>
    /// <param name="offset">The current offset to advance.</param>
    /// <param name="kind">The header data unit's storage layout.</param>
    /// <param name="type">The on-disk storage type.</param>
    /// <param name="cancellationToken">Cancels optional card scanning.</param>
    /// <returns>The optional header fields and framing counts.</returns>
    /// <exception cref="InvalidDataException">The group counts or END card are invalid.</exception>
    private static FitsHeaderValues ReadValues(
        ReadOnlySpan<byte> source,
        ref int offset,
        FitsHeaderDataUnitKind kind,
        FitsSampleType type,
        CancellationToken cancellationToken)
    {
        var primary = kind == FitsHeaderDataUnitKind.Primary;
        var parameterCount = primary ? 0 : FitsHeaderCards.RequireInteger(source, ref offset, "PCOUNT  "u8, cancellationToken);
        var groupCount = primary ? 1 : FitsHeaderCards.RequireInteger(source, ref offset, "GCOUNT  "u8, cancellationToken);
        if (kind == FitsHeaderDataUnitKind.Image && (parameterCount != 0 || groupCount != 1))
        {
            throw new InvalidDataException("FITS IMAGE extensions require PCOUNT=0 and GCOUNT=1.");
        }

        var values = new FitsHeaderValues(FitsScaling.Identity, false, parameterCount, groupCount, false);
        while (true)
        {
            var card = FitsHeaderCards.Read(source, ref offset, cancellationToken);
            var keyword = FitsHeaderCards.Name(card);
            if (keyword.SequenceEqual("END     "u8))
            {
                if (card[FitsFraming.KeywordBytes..].ContainsAnyExcept(FitsFraming.Space))
                {
                    throw new InvalidDataException("The FITS END card must not have a value or comment.");
                }

                return ValidateValues(values, type);
            }

            values = ReadKeyword(values, card, keyword, kind);
        }
    }

    /// <summary>Updates header data for recognised non-mandatory cards.</summary>
    /// <param name="values">The current header fields.</param>
    /// <param name="card">The entire card.</param>
    /// <param name="keyword">The padded keyword.</param>
    /// <param name="kind">The header data unit's storage layout.</param>
    /// <returns>The updated fields.</returns>
    private static FitsHeaderValues ReadKeyword(
        in FitsHeaderValues values,
        ReadOnlySpan<byte> card,
        ReadOnlySpan<byte> keyword,
        FitsHeaderDataUnitKind kind)
    {
        if (kind == FitsHeaderDataUnitKind.Table)
        {
            return keyword.SequenceEqual("ZIMAGE  "u8) ? values with { TiledImage = FitsHeaderCards.Logical(card) } : values;
        }

        return kind == FitsHeaderDataUnitKind.Other ? values : keyword switch
        {
            var key when kind == FitsHeaderDataUnitKind.Primary && key.SequenceEqual("GROUPS  "u8) => values with { RandomGroups = FitsHeaderCards.Logical(card) },
            var key when kind == FitsHeaderDataUnitKind.Primary && key.SequenceEqual("PCOUNT  "u8) => values with { ParameterCount = FitsHeaderCards.Integer(card) },
            var key when kind == FitsHeaderDataUnitKind.Primary && key.SequenceEqual("GCOUNT  "u8) => values with { GroupCount = FitsHeaderCards.Integer(card) },
            var key when key.SequenceEqual("BSCALE  "u8) => values with { Scaling = values.Scaling with { Scale = FitsHeaderCards.Real(card) } },
            var key when key.SequenceEqual("BZERO   "u8) => values with { Scaling = values.Scaling with { Zero = FitsHeaderCards.Real(card) } },
            var key when key.SequenceEqual("BLANK   "u8) => values with { Scaling = values.Scaling with { Blank = FitsHeaderCards.Integer(card) } },
            _ => values,
        };
    }

    /// <summary>Checks the physical binary table layout before inspecting its compressed-image metadata.</summary>
    /// <param name="header">The first optional card.</param>
    /// <param name="data">The start of table data.</param>
    /// <param name="rank">The number of physical axes.</param>
    /// <param name="shape">The physical row shape.</param>
    /// <param name="type">The physical BITPIX.</param>
    /// <param name="values">The physical grouping and supplemental byte counts.</param>
    /// <returns>The validated table framing.</returns>
    /// <exception cref="InvalidDataException">The binary table has invalid physical dimensions.</exception>
    private static FitsTileTable GetTileTable(int header, int data, long rank, in FitsShape shape, FitsSampleType type, in FitsHeaderValues values)
    {
        const int TableRank = 2;
        if (rank != TableRank || type != FitsSampleType.UnsignedByte || shape.Width <= 0 || shape.Height <= 0 || values.GroupCount != 1)
        {
            throw new InvalidDataException("Invalid FITS tiled binary table framing.");
        }

        return new(header, data, (int)shape.Width, (int)shape.Height, (int)values.ParameterCount);
    }

    /// <summary>Checks integer null markers and header data unit counts before calculating file extents.</summary>
    /// <param name="values">The parsed header values.</param>
    /// <param name="type">The raw storage type.</param>
    /// <returns>The validated values.</returns>
    /// <exception cref="InvalidDataException">The group counts or undefined sample marker are invalid.</exception>
    private static FitsHeaderValues ValidateValues(in FitsHeaderValues values, FitsSampleType type)
    {
        if (values.ParameterCount < 0 || values.GroupCount < 1)
        {
            throw new InvalidDataException("The FITS parameter or group count is invalid.");
        }

        if (values.Scaling.Blank is { } blank && !FitsSampleStorage.AllowsBlank(type, blank))
        {
            throw new InvalidDataException("The FITS BLANK marker is outside the integer sample type.");
        }

        return values;
    }

    /// <summary>Bounds the padded header and checks its ASCII-space fill.</summary>
    /// <param name="source">The entire file.</param>
    /// <param name="start">The header data unit start.</param>
    /// <param name="end">The position following the END card.</param>
    /// <returns>The start of the data block.</returns>
    /// <exception cref="InvalidDataException">The header padding is invalid or truncated.</exception>
    private static int GetDataOffset(ReadOnlySpan<byte> source, int start, int end)
    {
        var padded = start + FitsFraming.Padded(end - start);
        if (padded > source.Length || source[end..(int)padded].ContainsAnyExcept(FitsFraming.Space))
        {
            throw new InvalidDataException("FITS header block padding is missing or invalid.");
        }

        return (int)padded;
    }

    /// <summary>Bounds the data extent using the primary, extension, and random-groups framing equations.</summary>
    /// <param name="source">The entire file.</param>
    /// <param name="start">The start of data.</param>
    /// <param name="rank">The number of FITS axes.</param>
    /// <param name="shape">The stored dimensions.</param>
    /// <param name="type">The stored element type.</param>
    /// <param name="values">The header data unit grouping fields.</param>
    /// <param name="image">Whether the data padding is defined by the image rules.</param>
    /// <returns>The next header data unit position.</returns>
    /// <exception cref="InvalidDataException">The group geometry or data extent is invalid.</exception>
    private static int GetNextOffset(
        ReadOnlySpan<byte> source,
        int start,
        long rank,
        in FitsShape shape,
        FitsSampleType type,
        in FitsHeaderValues values,
        bool image)
    {
        if (values.RandomGroups && (rank < MinimumRandomGroupsAxes || shape.Width != 0))
        {
            throw new InvalidDataException("FITS random groups require NAXIS1=0 and at least two axes.");
        }

        var elements = values.RandomGroups ? shape.Tail : shape.Elements;
        var perGroup = Math.Min(values.ParameterCount, TooManyElements) + elements;
        var total = Multiply(Multiply(perGroup, values.GroupCount), FitsSampleStorage.Width(type));
        if (total > source.Length - start)
        {
            throw new InvalidDataException("FITS data is truncated.");
        }

        var padded = FitsFraming.Padded((int)total);
        if (padded > source.Length - start)
        {
            throw new InvalidDataException("FITS data padding is truncated.");
        }

        var nextOffset = start + (int)padded;
        if (image && source[(start + (int)total)..nextOffset].ContainsAnyExcept((byte)0))
        {
            throw new InvalidDataException("FITS image padding must be zero.");
        }

        return nextOffset;
    }

    /// <summary>Multiplies two nonnegative extents without overflow.</summary>
    /// <param name="left">The first factor.</param>
    /// <param name="right">The second factor.</param>
    /// <returns>The product saturated at the source span limit.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Multiply(long left, long right) =>
        Math.Min(Math.Min(left, TooManyElements) * Math.Min(right, TooManyElements), TooManyElements);
}
