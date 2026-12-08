// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Gif;

/// <summary>Writes single-image GIF89a files with exact indexed colour and binary transparency.</summary>
internal static class GifEncoder
{
    /// <summary>Writes packed RGBA8 using an exact colour table, ignoring RGB behind zero alpha.</summary>
    /// <param name="pixels">The packed top-down straight-alpha RGBA8 raster.</param>
    /// <param name="size">The raster dimensions, at most 65,535 on each axis.</param>
    /// <param name="destination">The writer that receives the GIF file.</param>
    /// <param name="cancellationToken">Cancels encoding; the writer may contain partial output.</param>
    /// <exception cref="ArgumentException">Fractional alpha or more than 256 colours would require lossy conversion.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        Validate(size, destination, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        Span<uint> colours = stackalloc uint[GifColours.MaximumColours];
        Span<ushort> slots = stackalloc ushort[GifEncoderPalette.Slots];
        var palette = new GifEncoderPalette(colours, slots);
        palette.AddPixels(pixels, size.Width, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Span<byte> paletteBytes = stackalloc byte[GifColours.MaximumColours * GifColours.EntryBytes];
        var redGreenBlue = paletteBytes[..(palette.Count * GifColours.EntryBytes)];
        palette.WriteRedGreenBlue(redGreenBlue);
        var minimumWidth = WriteHeader(size, redGreenBlue, palette.TransparentIndex, destination);
        GifLzwEncoder.Encode(new(pixels, colours, slots), size, minimumWidth, destination, cancellationToken);
        GifWriteHeaders.WriteTrailer(destination);
    }

    /// <summary>Writes byte indices and an explicit RGB table without quantization or remapping.</summary>
    /// <param name="indices">The top-down raster with one colour table index per pixel.</param>
    /// <param name="redGreenBluePalette">One to 256 RGB triplets in index order.</param>
    /// <param name="transparentIndex">The single transparent index, or -1 for an opaque raster.</param>
    /// <param name="size">The raster dimensions, at most 65,535 on each axis.</param>
    /// <param name="destination">The writer that receives the GIF file.</param>
    /// <param name="cancellationToken">Cancels encoding; the writer may contain partial output.</param>
    internal static void EncodeIndexed(
        ReadOnlySpan<byte> indices,
        ReadOnlySpan<byte> redGreenBluePalette,
        int transparentIndex,
        ImageSize size,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        Validate(size, destination, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfNotEqual((long)indices.Length, (long)size.Width * size.Height, nameof(indices));
        ValidatePalette(redGreenBluePalette, transparentIndex, indices, size.Width, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var minimumWidth = WriteHeader(size, redGreenBluePalette, transparentIndex, destination);
        GifLzwEncoder.Encode(new(indices), size, minimumWidth, destination, cancellationToken);
        GifWriteHeaders.WriteTrailer(destination);
    }

    /// <summary>Validates the common GIF geometry and writer arguments.</summary>
    /// <param name="size">The encoded raster dimensions.</param>
    /// <param name="destination">The GIF destination writer.</param>
    /// <param name="cancellationToken">Cancels encoding before any output is written.</param>
    internal static void Validate(ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, (int)ushort.MaxValue, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, (int)ushort.MaxValue, nameof(size));
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Rejects undefined indices and invalid colour tables before writing bytes.</summary>
    /// <param name="redGreenBlue">The RGB triplets in index order.</param>
    /// <param name="transparentIndex">The optional transparent entry.</param>
    /// <param name="indices">The image raster indices.</param>
    /// <param name="width">The raster row length.</param>
    /// <param name="cancellationToken">Cancels index validation between rows.</param>
    /// <exception cref="ArgumentException">The table is not RGB triplets or an index exceeds the table.</exception>
    private static void ValidatePalette(ReadOnlySpan<byte> redGreenBlue, int transparentIndex, ReadOnlySpan<byte> indices, int width, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(redGreenBlue.Length, GifColours.EntryBytes, nameof(redGreenBlue));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(redGreenBlue.Length, GifColours.EntryBytes * GifColours.MaximumColours, nameof(redGreenBlue));
        if (redGreenBlue.Length % GifColours.EntryBytes != 0)
        {
            throw new ArgumentException("The GIF palette must contain RGB triplets.", nameof(redGreenBlue));
        }

        var count = redGreenBlue.Length / GifColours.EntryBytes;
        ArgumentOutOfRangeException.ThrowIfLessThan(transparentIndex, -1);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(transparentIndex, count);
        if (count == GifColours.MaximumColours)
        {
            return;
        }

        for (var offset = 0; offset < indices.Length; offset += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (indices.Slice(offset, width).IndexOfAnyInRange((byte)count, byte.MaxValue) >= 0)
            {
                throw new ArgumentException("A GIF pixel index does not have a palette entry.", nameof(indices));
            }
        }
    }

    /// <summary>Writes the logical screen, padded global palette and first image descriptor.</summary>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="redGreenBlue">The unpadded palette.</param>
    /// <param name="transparentIndex">The optional transparent index.</param>
    /// <param name="destination">The encoded GIF destination.</param>
    /// <returns>The minimum LZW code size stored before the data blocks.</returns>
    private static int WriteHeader(ImageSize size, ReadOnlySpan<byte> redGreenBlue, int transparentIndex, IBufferWriter<byte> destination)
    {
        var paletteWidth = GifWriteHeaders.PaletteWidth(redGreenBlue);
        var screenBytes = GifWriteHeaders.ScreenLength + GifWriteHeaders.PaletteBytes(paletteWidth);
        var controlBytes = transparentIndex >= 0 ? GifWriteHeaders.ControlLength : 0;
        var length = screenBytes + controlBytes + GifWriteHeaders.ImageLength + 1;
        var header = destination.GetSpan(length)[..length];
        GifWriteHeaders.WriteScreen(header[..screenBytes], size, redGreenBlue, paletteWidth, transparentIndex >= 0 ? (byte)transparentIndex : (byte)0);
        if (transparentIndex >= 0)
        {
            GifWriteHeaders.WriteControl(header[screenBytes..], GifDisposal.Unspecified, 0, transparentIndex);
        }

        GifWriteHeaders.WriteImage(header[(screenBytes + controlBytes)..], size, 0, 0, 0);
        var minimumWidth = GifWriteHeaders.MinimumWidth(paletteWidth);
        header[^1] = (byte)minimumWidth;
        destination.Advance(length);
        return minimumWidth;
    }
}
