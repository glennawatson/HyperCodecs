// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Images;

/// <summary>Reads the first TIFF or BigTIFF page without buffering the encoded file.</summary>
public static class TiffStreams
{
    /// <summary>Reads the stored dimensions without reading its pixel segments.</summary>
    /// <param name="source">A readable, seekable stream positioned at the TIFF header. The stream stays open.</param>
    /// <param name="cancellationToken">Cancels directory discovery.</param>
    /// <returns>The first page's stored dimensions.</returns>
    /// <exception cref="ArgumentException">The source cannot be read or cannot seek.</exception>
    /// <exception cref="InvalidDataException">The TIFF directory is damaged or cannot be read.</exception>
    public static async ValueTask<ImageSize> GetSizeAsync(Stream source, CancellationToken cancellationToken)
    {
        using var directory = await TiffStreamDirectory.ReadAsync(source, 0, cancellationToken).ConfigureAwait(false);
        return directory.GetSize();
    }

    /// <summary>Decodes the first one-bit grayscale TIFF or BigTIFF page without loading the encoded file.</summary>
    /// <param name="source">A readable, seekable stream positioned at the TIFF header. The stream stays open.</param>
    /// <param name="destination">Receives byte-aligned rows in stored order, most significant bit first. One means white; unused bits are zero.</param>
    /// <param name="cancellationToken">Cancels directory and segment reads or decoding.</param>
    /// <returns>The first page's stored dimensions.</returns>
    /// <exception cref="ArgumentException">The source cannot be read or cannot seek.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="InvalidDataException">The directory or image data is damaged.</exception>
    /// <exception cref="NotSupportedException">The file is not an unsigned bilevel page with supported compression.</exception>
    public static async ValueTask<ImageSize> DecodeBilevelAsync(Stream source, Memory<byte> destination, CancellationToken cancellationToken)
    {
        using var directory = await TiffStreamDirectory.ReadAsync(source, sizeof(ulong), cancellationToken).ConfigureAwait(false);
        var size = directory.GetSize();
        await TiffStreamBilevelPixels.DecodeAsync(directory, size, GetOutput(destination, size.BilevelByteCount), cancellationToken).ConfigureAwait(false);
        return size;
    }

    /// <summary>Decodes the first 8-bit grayscale, red-green-blue or luma-chroma page, including sequential JPEG, to stored-order RGBA8.</summary>
    /// <param name="source">A readable, seekable stream positioned at the TIFF header. The stream stays open.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels directory discovery and pixel decoding.</param>
    /// <returns>The first page's stored dimensions.</returns>
    /// <exception cref="ArgumentException">The source cannot be read or cannot seek.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="InvalidDataException">The page data is damaged.</exception>
    /// <exception cref="NotSupportedException">The sample or compression layout cannot be read by the streaming decoder.</exception>
    public static async ValueTask<ImageSize> DecodeAsync(Stream source, Memory<byte> destination, CancellationToken cancellationToken)
    {
        using var directory = await TiffStreamDirectory.ReadAsync(source, TiffStreamLumaChromaLayout.FieldScratchBytes, cancellationToken).ConfigureAwait(false);
        var size = directory.GetSize();
        var output = GetOutput(destination, size.RedGreenBlueAlphaByteCount);
        if (directory.GetScalar(TiffStreamTag.Compression, 1) == TiffCompression.Jpeg)
        {
            await TiffStreamJpegPixels.DecodeAsync(directory, size, output, cancellationToken).ConfigureAwait(false);
        }
        else if (directory.GetScalar(TiffStreamTag.Photometric, ulong.MaxValue) == (ulong)TiffPhotometric.LumaChroma)
        {
            await TiffStreamLumaChromaPixels.DecodeAsync(directory, size, output, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            var layout = await TiffStreamLayout.ReadAsync(directory, size, cancellationToken).ConfigureAwait(false);
            await TiffStreamPixels.DecodeAsync(directory, layout, output, cancellationToken).ConfigureAwait(false);
        }

        return size;
    }

    /// <summary>Limits writes to the part of the buffer occupied by the page.</summary>
    /// <param name="destination">The caller's buffer.</param>
    /// <param name="length">The byte count of the page obtained from its directory.</param>
    /// <returns>The writable pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    private static Memory<byte> GetOutput(Memory<byte> destination, int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        return destination[..length];
    }
}
