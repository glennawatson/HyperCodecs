// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Tiff;

/// <summary>Reads one-bit TIFF strips and tiles directly from a seekable source.</summary>
internal static class TiffStreamBilevelPixels
{
    /// <summary>Decodes a page to packed white-is-one rows without buffering the file.</summary>
    /// <param name="directory">The first page directory and its source.</param>
    /// <param name="size">The visible page dimensions.</param>
    /// <param name="output">The exact packed page buffer.</param>
    /// <param name="cancellationToken">Cancels reading, expansion, or transfer.</param>
    /// <returns>The pending decode operation.</returns>
    internal static async ValueTask DecodeAsync(
        TiffStreamDirectory directory,
        ImageSize size,
        Memory<byte> output,
        CancellationToken cancellationToken)
    {
        var photo = ReadPhotometric(in directory);
        var grid = TiffStreamSegmentGrid.Read(directory, size, 1);
        var geometry = new TiffGeometry(size, grid.Width, grid.Height, grid.Tiled);
        var format = ReadFormat(in directory, geometry);
        var stride = ImageSize.BilevelRowBytes(size.Width);
        var storedStride = ImageSize.BilevelRowBytes(grid.Width);
        var rented = grid.Tiled ? RentTile(storedStride, grid.Height) : null;
        try
        {
            using var zlib = new BoundedZlibSession(TiffCompression.IsDeflate(format.Compression), managed: true);
            var reader = new TiffStreamSegmentReader(directory.Scratch, zlib);
            for (var index = 0; index < grid.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var rectangle = geometry.Place(index);
                var target = output[(rectangle.Y * stride)..];
                var length = storedStride * rectangle.StoredRows;
                var segment = rented is null ? target[..length] : rented.AsMemory(0, length);
                await TiffStreamSegmentReader.ReadAsync(reader, directory, grid, index, format with { Rows = rectangle.StoredRows }, segment, cancellationToken).ConfigureAwait(false);
                TiffBilevelRows.Write(segment.Span, target.Span, new(rectangle, storedStride, stride, photo == TiffPhotometric.WhiteIsZero, false), cancellationToken);
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Validates that each pixel consists of one unsigned black-or-white sample.</summary>
    /// <param name="directory">The first page's fields.</param>
    /// <returns>The stored sample polarity.</returns>
    /// <exception cref="NotSupportedException">The page does not store unsigned bilevel samples.</exception>
    private static TiffPhotometric ReadPhotometric(in TiffStreamDirectory directory)
    {
        var photo = directory.GetScalar(TiffStreamTag.Photometric, ulong.MaxValue);
        if (photo is not ((ulong)TiffPhotometric.WhiteIsZero or (ulong)TiffPhotometric.BlackIsZero)
            || directory.GetScalar(TiffStreamTag.BitsPerSample, 1) != 1
            || directory.GetScalar(TiffStreamTag.SamplesPerPixel, 1) != 1
            || directory.GetScalar(TiffStreamTag.SampleFormat, TiffSampleLayout.UnsignedInteger) != TiffSampleLayout.UnsignedInteger
            || directory.GetScalar(TiffStreamTag.PlanarConfiguration, 1) is not (1 or TiffSampleLayout.SeparatePlanes)
            || directory.GetScalar(TiffStreamTag.Predictor, 1) != 1)
        {
            throw new NotSupportedException("Packed TIFF streaming requires unsigned, undifferenced one-bit grayscale.");
        }

        return (TiffPhotometric)photo;
    }

    /// <summary>Checks bilevel-compatible coding and the alignment of tile edges.</summary>
    /// <param name="directory">The first page's fields.</param>
    /// <param name="geometry">The stored strip or tile sizes.</param>
    /// <returns>The segment coding with a height supplied later.</returns>
    /// <exception cref="NotSupportedException">The layout does not use bilevel-compatible strips or tiles.</exception>
    private static TiffSegmentFormat ReadFormat(in TiffStreamDirectory directory, TiffGeometry geometry)
    {
        var compression = ReadUInt32(in directory, TiffStreamTag.Compression, TiffCompression.Uncompressed);
        if (compression == TiffCompression.Jpeg || (geometry.Tiled && (!TiffGeometry.IsTileDimension((uint)geometry.Width) || !TiffGeometry.IsTileDimension((uint)geometry.Height))))
        {
            throw new NotSupportedException("Packed TIFF streaming requires non-JPEG strips or tiles with dimensions divisible by sixteen.");
        }

        return TiffCompression.CreateFormat(
            compression,
            geometry.Width,
            ReadUInt32(in directory, TiffStreamTag.FillOrder, 1),
            ReadUInt32(in directory, TiffStreamTag.T4Options, 0),
            ReadUInt32(in directory, TiffStreamTag.T6Options, 0));
    }

    /// <summary>Reads a scalar TIFF field that must fit in a LONG.</summary>
    /// <param name="directory">The first page's fields.</param>
    /// <param name="tag">The tag to read.</param>
    /// <param name="defaultValue">The value when the tag is absent.</param>
    /// <returns>The unsigned value.</returns>
    /// <exception cref="InvalidDataException">The scalar exceeds 32 bits.</exception>
    private static uint ReadUInt32(in TiffStreamDirectory directory, TiffStreamTag tag, uint defaultValue)
    {
        var value = directory.GetScalar(tag, defaultValue);
        return value <= uint.MaxValue ? (uint)value : throw new InvalidDataException("A TIFF scalar exceeds 32 bits.");
    }

    /// <summary>Rents one packed tile, including its invisible padding.</summary>
    /// <param name="stride">The number of bytes per tile row.</param>
    /// <param name="height">The stored number of tile rows.</param>
    /// <returns>The reusable tile buffer.</returns>
    /// <exception cref="InvalidDataException">The packed tile does not fit in one array.</exception>
    private static byte[] RentTile(int stride, int height)
    {
        var length = (long)stride * height;
        return length <= Array.MaxLength ? ArrayPool<byte>.Shared.Rent((int)length) : throw new InvalidDataException("The packed TIFF tile does not fit in one buffer.");
    }
}
