// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Exif;

namespace HyperCodecs.Images;

/// <summary>Writes the original TIFF block of an Exif snapshot, with optional JPEG APP1 framing.</summary>
public static class ExifMetadataWriter
{
    /// <summary>Appends the snapshot's TIFF block without the Exif identifier or a JPEG marker.</summary>
    /// <param name="metadata">A metadata snapshot backed by unchanged input bytes.</param>
    /// <param name="destination">The writer receiving the original TIFF block.</param>
    /// <param name="cancellationToken">Cancels the write before the writer advances.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The snapshot is uninitialized.</exception>
    public static void WriteTiff(in ExifMetadata metadata, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var source = GetTiffBlock(in metadata);
        source.CopyTo(destination.GetSpan(source.Length));
        cancellationToken.ThrowIfCancellationRequested();
        destination.Advance(source.Length);
    }

    /// <summary>Appends a complete Exif APP1 segment for insertion immediately after a JPEG's SOI marker.</summary>
    /// <param name="metadata">A metadata snapshot for a compressed primary image, backed by unchanged input bytes.</param>
    /// <param name="destination">The writer receiving the marker, length, identifier, and original TIFF block.</param>
    /// <param name="cancellationToken">Cancels validation or writing before the writer advances.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The snapshot is uninitialized or too large for a single APP1 segment.</exception>
    /// <exception cref="InvalidDataException">An uncompressed thumbnail strip points outside the snapshot or is empty.</exception>
    /// <exception cref="NotSupportedException">The snapshot has primary TIFF raster fields or additional TIFF pages.</exception>
    public static void WriteJpegApplication1(in ExifMetadata metadata, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var source = GetTiffBlock(in metadata);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(source.Length, ExifApplicationSegment1.MaximumTiffBytes, nameof(metadata));
        ExifApplicationSegment1.Validate(in metadata, cancellationToken);

        var length = ExifApplicationSegment1.PrefixLength + source.Length;
        var output = destination.GetSpan(length)[..length];

        // Copy the block before writing the prefix in case the input overlaps the writer's span.
        source.CopyTo(output[ExifApplicationSegment1.PrefixLength..]);
        ExifApplicationSegment1.WritePrefix(output, length);
        cancellationToken.ThrowIfCancellationRequested();
        destination.Advance(length);
    }

    /// <summary>Gets the exact bytes retained by an initialized snapshot.</summary>
    /// <param name="metadata">The source snapshot.</param>
    /// <returns>The TIFF block.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The snapshot is uninitialized.</exception>
    private static ReadOnlySpan<byte> GetTiffBlock(in ExifMetadata metadata)
    {
        var source = metadata.TiffBlock.Span;
        ArgumentOutOfRangeException.ThrowIfZero(source.Length, nameof(metadata));
        return source;
    }
}
