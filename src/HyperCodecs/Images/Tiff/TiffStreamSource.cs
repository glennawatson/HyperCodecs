// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Reads requested ranges relative to an embedded or standalone TIFF header.</summary>
/// <param name="Stream">The caller's seekable stream.</param>
/// <param name="Start">The stream position of the TIFF header.</param>
/// <param name="Length">The number of readable bytes left from the header.</param>
internal readonly record struct TiffStreamSource(Stream Stream, long Start, ulong Length)
{
    /// <summary>Captures the range of the stream available to the image.</summary>
    /// <param name="stream">The readable, seekable stream at the TIFF header.</param>
    /// <returns>The source range.</returns>
    /// <exception cref="ArgumentException">The source cannot be read or cannot seek.</exception>
    /// <exception cref="InvalidDataException">The stream is positioned outside its bounds.</exception>
    internal static TiffStreamSource Open(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new ArgumentException("A readable, seekable stream is required.", nameof(stream));
        }

        var start = stream.Position;
        var length = stream.Length;
        if (start < 0 || start > length)
        {
            throw new InvalidDataException("The TIFF header is outside the stream.");
        }

        return new(stream, start, (ulong)(length - start));
    }

    /// <summary>Checks a full unsigned range before seeking or allocating a buffer.</summary>
    /// <param name="offset">The image-relative byte position.</param>
    /// <param name="length">The requested length.</param>
    /// <exception cref="InvalidDataException">The range extends beyond the source.</exception>
    internal void CheckRange(ulong offset, ulong length)
    {
        if (offset > Length || length > Length - offset)
        {
            throw new InvalidDataException("TIFF data points outside the stream.");
        }
    }

    /// <summary>Reads a bounded byte range without consuming any gap before it.</summary>
    /// <param name="offset">The image-relative byte position.</param>
    /// <param name="destination">The range's destination.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pending read.</returns>
    /// <exception cref="InvalidDataException">The source is truncated.</exception>
    internal async ValueTask ReadAsync(ulong offset, Memory<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CheckRange(offset, (ulong)destination.Length);
        Stream.Position = Start + (long)offset;
        try
        {
            await Stream.ReadExactlyAsync(destination, cancellationToken).ConfigureAwait(false);
        }
        catch (EndOfStreamException exception)
        {
            throw new InvalidDataException("The TIFF stream is truncated.", exception);
        }
    }
}
