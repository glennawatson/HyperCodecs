// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Images.Dng;

/// <summary>Reads stored Digital Negative sensor values without applying camera processing.</summary>
internal static class DngRaw
{
    /// <summary>Uncompressed TIFF segment data.</summary>
    internal const ulong Uncompressed = 1;

    /// <summary>JPEG-compressed TIFF segment data.</summary>
    internal const ulong Jpeg = 7;

    /// <summary>The number of bits per byte.</summary>
    internal const int ByteBits = 8;

    /// <summary>The maximum DNG unsigned precision.</summary>
    private const int MaximumDepth = 32;

    /// <summary>The IEEE floating point sample format.</summary>
    private const ulong FloatFormat = 3;

    /// <summary>The number of coordinates in the active area tag.</summary>
    private const int AreaCoordinates = 4;

    /// <summary>The third coordinate in the active area tag.</summary>
    private const int BottomEdge = 2;

    /// <summary>The fourth coordinate in the active area tag.</summary>
    private const int RightEdge = 3;

    /// <summary>The tag for raw row interleaving.</summary>
    private const ushort RowInterleaveFactor = 50_975;

    /// <summary>The tag for ordered blocks inside raw tiles.</summary>
    private const ushort SubTileBlockSize = 50_974;

    /// <summary>The row and column size of a block inside a tile.</summary>
    private const int SubTileDimensions = 2;

    /// <summary>Describes the full-resolution image and its active region.</summary>
    /// <param name="directory">The directory containing the primary raw image tags.</param>
    /// <param name="cancellationToken">Cancels sample format and precision validation.</param>
    /// <returns>The stored sensor dimensions, sample representation and active area.</returns>
    /// <exception cref="InvalidDataException">The raw layout is incomplete or inconsistent.</exception>
    internal static DngRawLayout ReadLayout(DngDirectory directory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var size = DngSelection.ReadSize(directory);
        var samples = directory.ReadPositive(DngTags.SamplesPerPixel, 1);
        var bits = ReadUniform(directory.Find(DngTags.BitsPerSample), samples, 0, cancellationToken);
        var format = ReadUniform(directory.Find(DngTags.SampleFormat), samples, 1, cancellationToken);
        if (bits is < ByteBits or > MaximumDepth || format is not (1 or FloatFormat))
        {
            throw new InvalidDataException("Invalid Digital Negative raw sample precision or format.");
        }

        var colorFilterArray = directory.ReadScalar(DngTags.Photometric, 0) == DngSelection.ColorFilterArray;
        if (colorFilterArray && samples != 1)
        {
            throw new InvalidDataException("A Digital Negative color filter array must use one sample per pixel.");
        }

        return ApplyActiveArea(directory.Find(DngTags.ActiveArea), new(size, samples, (int)bits, format == FloatFormat, colorFilterArray, 0, 0, size));
    }

    /// <summary>Reads the row-major sensor samples into the caller's buffer.</summary>
    /// <param name="directory">The raw image directory.</param>
    /// <param name="layout">The checked raw dimensions and sample format.</param>
    /// <param name="destination">The caller's interleaved buffer, including masked pixels.</param>
    /// <param name="cancellationToken">Cancels decoding and row placement.</param>
    /// <exception cref="ArgumentOutOfRangeException">The destination does not fit the stored samples.</exception>
    internal static void Decode(DngDirectory directory, in DngRawLayout layout, Span<uint> destination, CancellationToken cancellationToken)
    {
        var compression = directory.ReadScalar(DngTags.Compression, Uncompressed);
        ValidateDecoder(directory, layout, compression);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, layout.SampleCount, nameof(destination));

        var raster = new DngRaster(directory, layout.Size, layout.SamplesPerPixel);
        var segmentChannels = raster.IsPlanar ? 1 : layout.SamplesPerPixel;
        for (var index = 0; index < raster.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var segment = raster.Segment(index);
            var data = raster.Data(directory.Source, index);
            var target = new DngRawTarget(destination, layout, segment, segmentChannels);
            if (compression == Uncompressed)
            {
                DecodePacked(data, target, directory.Header, cancellationToken);
            }
            else
            {
                DngLosslessJpeg.Decode(data, target, cancellationToken);
            }
        }
    }

    /// <summary>Reads a tag whose value must be the same for all samples.</summary>
    /// <param name="field">The TIFF field describing the sample properties.</param>
    /// <param name="samples">The number of samples per pixel.</param>
    /// <param name="defaultValue">The fallback when the field is absent.</param>
    /// <param name="cancellationToken">Cancels checks of multi-element fields.</param>
    /// <returns>The common field value or the fallback.</returns>
    /// <exception cref="InvalidDataException">The field has an unexpected count or different values per channel.</exception>
    internal static ulong ReadUniform(DngField field, int samples, ulong defaultValue, CancellationToken cancellationToken)
    {
        if (field.Count == 0)
        {
            return defaultValue;
        }

        if (field.Count != 1 && field.Count != samples)
        {
            throw new InvalidDataException("A Digital Negative sample field has the wrong element count.");
        }

        var value = field.ReadUnsigned(0);
        for (var index = 1; index < field.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (field.ReadUnsigned(index) != value)
            {
                throw new InvalidDataException("Digital Negative samples have inconsistent formats or precision.");
            }
        }

        return value;
    }

    /// <summary>Checks that sample layout and compression can be decoded as unsigned integers.</summary>
    /// <param name="directory">The raw image directory.</param>
    /// <param name="layout">The checked raw sample layout.</param>
    /// <param name="compression">The TIFF compression code.</param>
    /// <exception cref="NotSupportedException">The raw samples, compression or storage order are unsupported.</exception>
    private static void ValidateDecoder(DngDirectory directory, in DngRawLayout layout, ulong compression)
    {
        if (layout.IsFloatingPoint || compression is not (Uncompressed or Jpeg))
        {
            throw new NotSupportedException("Only uncompressed or lossless JPEG unsigned Digital Negative raw samples are supported.");
        }

        if (directory.ReadScalar(DngTags.FillOrder, 1) != 1 || directory.ReadScalar(RowInterleaveFactor, 1) != 1)
        {
            throw new NotSupportedException("The Digital Negative raw bit or row order is not supported.");
        }

        var blocks = directory.Find(SubTileBlockSize);
        if (blocks.Count != 0 && (blocks.Count != SubTileDimensions || blocks.ReadUnsigned(0) != 1 || blocks.ReadUnsigned(1) != 1))
        {
            throw new NotSupportedException("The Digital Negative raw tile block order is not supported.");
        }
    }

    /// <summary>Reads an uncompressed segment using the DNG packing rules.</summary>
    /// <param name="data">The encoded raw segment.</param>
    /// <param name="target">The raw image destination and segment geometry.</param>
    /// <param name="header">The file byte order for naturally aligned samples.</param>
    /// <param name="cancellationToken">Cancels raw row decoding.</param>
    /// <exception cref="InvalidDataException">The segment length differs from the packed row geometry.</exception>
    private static void DecodePacked(ReadOnlySpan<byte> data, DngRawTarget target, TiffDirectoryHeader header, CancellationToken cancellationToken)
    {
        var rowBytes = (((long)target.StoredRowSamples * target.Layout.BitsPerSample) + ByteBits - 1) / ByteBits;
        if (rowBytes > data.Length / target.Segment.StoredHeight || rowBytes * target.Segment.StoredHeight != data.Length)
        {
            throw new InvalidDataException("The uncompressed Digital Negative segment has an unexpected byte length.");
        }

        for (var row = 0; row < target.Segment.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = data.Slice(row * (int)rowBytes, (int)rowBytes);
            DecodeRow(line, target, row, header);
        }
    }

    /// <summary>Widens common packed widths directly into contiguous rows when possible.</summary>
    /// <param name="line">One encoded row, including any padded samples.</param>
    /// <param name="target">The raw image destination and segment geometry.</param>
    /// <param name="row">The zero-based row index within the segment.</param>
    /// <param name="header">The file byte order for naturally aligned samples.</param>
    private static void DecodeRow(ReadOnlySpan<byte> line, DngRawTarget target, int row, TiffDirectoryHeader header)
    {
        var bits = target.Layout.BitsPerSample;
        if (target.IsContiguous && DngSampleWidening.TryWrite(line, target.ContiguousRow(row), bits, header.LittleEndian))
        {
            return;
        }

        for (var sample = 0; sample < target.VisibleRowSamples; sample++)
        {
            target.Write(row, sample, ReadSample(line, sample, bits, header));
        }
    }

    /// <summary>Reads a sample using file byte order for native widths and most significant bit-first otherwise.</summary>
    /// <param name="row">The encoded row including its final partial byte.</param>
    /// <param name="index">The zero-based sample index in the row.</param>
    /// <param name="bits">The precision of one sample.</param>
    /// <param name="header">The byte order used for whole-word samples.</param>
    /// <returns>The exact unsigned sample value.</returns>
    private static uint ReadSample(ReadOnlySpan<byte> row, int index, int bits, TiffDirectoryHeader header) => bits switch
    {
        ByteBits => row[index],
        ByteBits * sizeof(ushort) => header.ReadUInt16(row[(index * sizeof(ushort))..]),
        MaximumDepth => header.ReadUInt32(row[(index * sizeof(uint))..]),
        _ => ReadPackedSample(row, (long)index * bits, bits)
    };

    /// <summary>Unpacks a non-native sample without reading beyond the row.</summary>
    /// <param name="row">The most significant bit-first packed row.</param>
    /// <param name="bitOffset">The sample's first bit relative to the row.</param>
    /// <param name="bits">The number of bits in the sample.</param>
    /// <returns>The unpacked unsigned value.</returns>
    private static uint ReadPackedSample(ReadOnlySpan<byte> row, long bitOffset, int bits)
    {
        var index = (int)(bitOffset / ByteBits);
        var skip = (int)(bitOffset % ByteBits);
        var bytes = (skip + bits + ByteBits - 1) / ByteBits;
        var value = 0UL;
        for (var offset = 0; offset < bytes; offset++)
        {
            value = (value << ByteBits) | row[index + offset];
        }

        return (uint)((value >> ((bytes * ByteBits) - (skip + bits))) & ((1UL << bits) - 1));
    }

    /// <summary>Reads the top, left, bottom and right edges of the active image.</summary>
    /// <param name="field">The optional DNG ActiveArea field.</param>
    /// <param name="layout">The raw geometry before applying active edges.</param>
    /// <returns>The layout with the active rectangle, or the original layout when the field is absent.</returns>
    /// <exception cref="InvalidDataException">The field is malformed or places the active image outside the stored dimensions.</exception>
    private static DngRawLayout ApplyActiveArea(DngField field, in DngRawLayout layout)
    {
        if (field.Count == 0)
        {
            return layout;
        }

        if (field.Count != AreaCoordinates || field.Type is not (TiffFieldType.Short or TiffFieldType.Long))
        {
            throw new InvalidDataException("Invalid Digital Negative active area field.");
        }

        var top = field.ReadUnsigned(0);
        var left = field.ReadUnsigned(1);
        var bottom = field.ReadUnsigned(BottomEdge);
        var right = field.ReadUnsigned(RightEdge);
        if (right <= left || bottom <= top || right > (uint)layout.Size.Width || bottom > (uint)layout.Size.Height)
        {
            throw new InvalidDataException("The Digital Negative active area is outside the raw image.");
        }

        return layout with { ActiveLeft = (int)left, ActiveTop = (int)top, ActiveSize = new((int)(right - left), (int)(bottom - top)) };
    }
}
