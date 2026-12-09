// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.Djvu;

/// <summary>Composites JPEG colour planes using a packed Group 4 selection mask.</summary>
internal static class DjvuRaster
{
    /// <summary>Decodes the page into top-down RGBA in the stored orientation.</summary>
    /// <param name="source">The document containing the raster chunks.</param>
    /// <param name="destination">The exact-size packed RGBA buffer.</param>
    /// <param name="layers">The supported raster contributions.</param>
    /// <param name="size">The stored page dimensions.</param>
    /// <param name="cancellationToken">Cancels decompression and compositing.</param>
    internal static void Decode(ReadOnlyMemory<byte> source, Span<byte> destination, in DjvuLayers layers, ImageSize size, CancellationToken cancellationToken)
    {
        if (layers.Background.Length == 0)
        {
            SetBackground(destination, size, cancellationToken);
        }
        else
        {
            DecodeJpeg(source.Slice(layers.Background.Offset, layers.Background.Length), destination, size, cancellationToken);
        }

        if (layers.Mask.Length != 0)
        {
            DecodeMask(source, destination, layers, size, cancellationToken);
        }
    }

    /// <summary>Fills the page with opaque white when no background is encoded.</summary>
    /// <param name="destination">The packed RGBA buffer.</param>
    /// <param name="size">The stored page dimensions.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void SetBackground(Span<byte> destination, ImageSize size, CancellationToken cancellationToken)
    {
        var stride = size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            destination.Slice(row * stride, stride).Fill(byte.MaxValue);
        }
    }

    /// <summary>Decodes a colour layer whose dimensions match the DjVu page.</summary>
    /// <param name="source">The complete JPEG bitstream.</param>
    /// <param name="destination">The packed RGBA buffer.</param>
    /// <param name="size">The stored page dimensions.</param>
    /// <param name="cancellationToken">Cancels JPEG decoding.</param>
    /// <exception cref="InvalidDataException">The layer does not contain a JPEG stream.</exception>
    /// <exception cref="NotSupportedException">The layer dimensions differ from the page dimensions.</exception>
    private static void DecodeJpeg(ReadOnlyMemory<byte> source, Span<byte> destination, ImageSize size, CancellationToken cancellationToken)
    {
        if (!JpegHeader.Matches(source.Span))
        {
            throw new InvalidDataException("A DjVu JPEG layer does not contain a JPEG stream.");
        }

        if (JpegHeader.Read(source.Span, sizeOnly: true, cancellationToken).Size != size)
        {
            throw new NotSupportedException("DjVu JPEG layers must match the page dimensions.");
        }

        _ = JpegImage.Decode(source, destination, cancellationToken);
    }

    /// <summary>Decodes the selection mask and releases its rented packed rows.</summary>
    /// <param name="source">The document containing the raster chunks.</param>
    /// <param name="destination">The packed RGBA buffer with the background in place.</param>
    /// <param name="layers">The supported raster contributions.</param>
    /// <param name="size">The stored page dimensions.</param>
    /// <param name="cancellationToken">Cancels decompression and compositing.</param>
    private static void DecodeMask(ReadOnlyMemory<byte> source, Span<byte> destination, in DjvuLayers layers, ImageSize size, CancellationToken cancellationToken)
    {
        var maskLength = DjvuCcittGroupFour.GetStride(size.Width) * size.Height;
        var maskBuffer = ArrayPool<byte>.Shared.Rent(maskLength);
        try
        {
            var mask = maskBuffer.AsSpan(0, maskLength);
            DjvuCcittGroupFour.Decode(source.Span.Slice(layers.Mask.Offset, layers.Mask.Length), mask, size, cancellationToken);
            DecodeForeground(source.Slice(layers.Foreground.Offset, layers.Foreground.Length), destination, mask, size, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(maskBuffer);
        }
    }

    /// <summary>Overlays the JPEG colour plane, or opaque black where no foreground is encoded.</summary>
    /// <param name="source">The optional complete JPEG bitstream.</param>
    /// <param name="destination">The packed RGBA buffer with the background in place.</param>
    /// <param name="mask">Packed selection rows.</param>
    /// <param name="size">The stored page dimensions.</param>
    /// <param name="cancellationToken">Cancels decompression and compositing.</param>
    private static void DecodeForeground(ReadOnlyMemory<byte> source, Span<byte> destination, ReadOnlySpan<byte> mask, ImageSize size, CancellationToken cancellationToken)
    {
        if (source.IsEmpty)
        {
            Composite(MemoryMarshal.Cast<byte, uint>(destination), [], mask, size, cancellationToken);
            return;
        }

        var foregroundBuffer = ArrayPool<byte>.Shared.Rent(destination.Length);
        try
        {
            var foreground = foregroundBuffer.AsSpan(0, destination.Length);
            DecodeJpeg(source, foreground, size, cancellationToken);
            Composite(MemoryMarshal.Cast<byte, uint>(destination), MemoryMarshal.Cast<byte, uint>(foreground), mask, size, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(foregroundBuffer);
        }
    }

    /// <summary>Copies selected pixels from the foreground into the background.</summary>
    /// <param name="destination">The output as one word per pixel.</param>
    /// <param name="foreground">Optional foreground words.</param>
    /// <param name="mask">The packed selection mask.</param>
    /// <param name="size">The stored page dimensions.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void Composite(Span<uint> destination, ReadOnlySpan<uint> foreground, ReadOnlySpan<byte> mask, ImageSize size, CancellationToken cancellationToken)
    {
        var maskStride = DjvuCcittGroupFour.GetStride(size.Width);
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var offset = row * size.Width;
            var foregroundRow = foreground.IsEmpty ? foreground : foreground.Slice(offset, size.Width);
            DjvuMaskPixels.CompositeRow(destination.Slice(offset, size.Width), foregroundRow, mask.Slice(row * maskStride, maskStride));
        }
    }
}
