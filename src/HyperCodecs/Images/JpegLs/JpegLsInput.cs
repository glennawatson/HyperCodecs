// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.JpegLs;

/// <summary>Validates and extracts the opaque components visible to the JPEG-LS encoder.</summary>
internal static class JpegLsInput
{
    /// <summary>The byte offset of blue within the input pixel.</summary>
    private const int Blue = 2;

    /// <summary>The byte offset of alpha within the input pixel.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>Gets a mask selecting the alpha bytes of four consecutive pixels.</summary>
    private static ReadOnlySpan<byte> AlphaPositions =>
        [0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF];

    /// <summary>Gets the layout for a gray pixel made by keeping red and alpha.</summary>
    private static ReadOnlySpan<byte> GrayPositions =>
        [0x00, 0x00, 0x00, 0x03, 0x04, 0x04, 0x04, 0x07, 0x08, 0x08, 0x08, 0x0B, 0x0C, 0x0C, 0x0C, 0x0F];

    /// <summary>Gets the offsets that gather the first four samples of a component.</summary>
    private static ReadOnlySpan<byte> LowerPositions =>
        [0x00, 0x04, 0x08, 0x0C, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80];

    /// <summary>Gets the offsets that gather the next four samples of a component.</summary>
    private static ReadOnlySpan<byte> UpperPositions =>
        [0x80, 0x80, 0x80, 0x80, 0x00, 0x04, 0x08, 0x0C, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80];

    /// <summary>Validates opacity and selects one component only if all three colours match.</summary>
    /// <param name="pixels">The exact packed RGBA8 image.</param>
    /// <param name="size">The input dimensions.</param>
    /// <param name="cancellationToken">Cancels the inspection between rows.</param>
    /// <returns>The required number of frame components.</returns>
    internal static int GetComponentCount(ReadOnlySpan<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        var isRedGreenBlue = false;
        var rowBytes = size.Width * ImageSize.PixelBytes;
        for (var offset = 0; offset < pixels.Length; offset += rowBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            isRedGreenBlue |= ContainsColour(pixels.Slice(offset, rowBytes));
        }

        return isRedGreenBlue ? JpegLsFrame.RedGreenBlueComponents : 1;
    }

    /// <summary>Extracts one component into the caller's sample row without writing its virtual edges.</summary>
    /// <param name="source">One packed RGBA source row.</param>
    /// <param name="destination">One sample per pixel.</param>
    /// <param name="channel">The byte offset of the component within its pixel.</param>
    internal static void CopyComponent(ReadOnlySpan<byte> source, Span<ushort> destination, int channel)
    {
        var copied = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            copied = CopyVectors(source, destination, channel);
        }

        for (; copied < destination.Length; copied++)
        {
            destination[copied] = source[(copied * ImageSize.PixelBytes) + channel];
        }
    }

    /// <summary>Checks a row's opacity and tests for distinct colour channels.</summary>
    /// <param name="pixels">One row of packed pixels.</param>
    /// <returns>Whether one or more pixels require RGB storage.</returns>
    /// <exception cref="ArgumentException">A pixel has an alpha sample below 255.</exception>
    private static bool ContainsColour(ReadOnlySpan<byte> pixels)
    {
        var offset = 0;
        var isRedGreenBlue = false;
        if (Vector128.IsHardwareAccelerated)
        {
            var alpha = Vector128.Create(AlphaPositions);
            var gray = Vector128.Create(GrayPositions);
            for (; offset <= pixels.Length - Vector128<byte>.Count; offset += Vector128<byte>.Count)
            {
                var block = Vector128.Create(pixels[offset..]);
                EnsureOpacity((block & alpha) == alpha);
                isRedGreenBlue |= block != Vector128.Shuffle(block, gray);
            }
        }

        for (; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            EnsureOpacity(pixels[offset + Alpha] == byte.MaxValue);
            isRedGreenBlue |= pixels[offset] != pixels[offset + 1] || pixels[offset] != pixels[offset + Blue];
        }

        return isRedGreenBlue;
    }

    /// <summary>Rejects a pixel without full opacity before header output.</summary>
    /// <param name="opaque">Whether the supplied pixel or block is fully opaque.</param>
    /// <exception cref="ArgumentException">JPEG-LS output cannot preserve the supplied alpha.</exception>
    private static void EnsureOpacity(bool opaque)
    {
        if (!opaque)
        {
            throw new ArgumentException("JPEG-LS encoding requires opaque RGBA pixels.");
        }
    }

    /// <summary>Extracts only full vectors of sample words, leaving the tail to the caller.</summary>
    /// <param name="source">One packed RGBA source row.</param>
    /// <param name="destination">One sample per pixel.</param>
    /// <param name="channel">The byte offset of the component within its pixel.</param>
    /// <returns>The number of samples written.</returns>
    private static int CopyVectors(ReadOnlySpan<byte> source, Span<ushort> destination, int channel)
    {
        var channelOffset = Vector128.Create((byte)channel);
        var lower = Vector128.Create(LowerPositions) + channelOffset;
        var upper = Vector128.Create(UpperPositions) + channelOffset;
        var copied = 0;
        for (; copied <= destination.Length - Vector128<ushort>.Count; copied += Vector128<ushort>.Count)
        {
            var block = source[(copied * ImageSize.PixelBytes)..];
            var first = Vector128.Shuffle(Vector128.Create(block), lower);
            var second = Vector128.Shuffle(Vector128.Create(block[Vector128<byte>.Count..]), upper);
            Vector128.WidenLower(first | second).CopyTo(destination[copied..]);
        }

        return copied;
    }
}
