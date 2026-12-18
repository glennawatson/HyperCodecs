// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Gif;

/// <summary>Decodes a GIF image's LZW payload directly to its output canvas.</summary>
internal static class GifLzw
{
    /// <summary>The minimum allowed initial code width, even for a two-colour image.</summary>
    private const int MinimumInitialWidth = 2;

    /// <summary>The maximum allowed initial code width.</summary>
    private const int MaximumInitialWidth = 8;

    /// <summary>Reads the initial code width preceding the image data sub-blocks.</summary>
    /// <param name="blocks">The GIF framing cursor.</param>
    /// <returns>The initial code width.</returns>
    /// <exception cref="InvalidDataException">The code width is outside the GIF LZW range.</exception>
    internal static int ReadMinimumWidth(ref GifBlocks blocks)
    {
        var width = blocks.ReadByte();
        return width is >= MinimumInitialWidth and <= MaximumInitialWidth
            ? width
            : throw new InvalidDataException("Invalid GIF initial LZW code width.");
    }

    /// <summary>Writes the validated number of image pixels.</summary>
    /// <typeparam name="TPixel">The packed destination pixel type.</typeparam>
    /// <param name="blocks">The stream at the first image data sub-block.</param>
    /// <param name="minimumWidth">The width of a literal colour index.</param>
    /// <param name="pixels">The canvas cursor and cancellation token.</param>
    /// <returns>The stream after the image data.</returns>
    /// <exception cref="InvalidDataException">The payload is malformed or ends before all the pixels are written.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static GifBlocks Decode<TPixel>(GifBlocks blocks, int minimumWidth, scoped GifPixels<TPixel> pixels)
        where TPixel : unmanaged =>
        Decode(blocks, minimumWidth, pixels, GifFirstImageReadMode.Strict);

    /// <summary>Writes the image, applying the selected rule for incomplete pixel data.</summary>
    /// <typeparam name="TPixel">The packed destination pixel type.</typeparam>
    /// <param name="blocks">The stream at the first image data sub-block.</param>
    /// <param name="minimumWidth">The width of a literal colour index.</param>
    /// <param name="pixels">The canvas cursor and cancellation token.</param>
    /// <param name="mode">The image import rules.</param>
    /// <returns>The stream after the image data.</returns>
    [SkipLocalsInit]
    internal static GifBlocks Decode<TPixel>(GifBlocks blocks, int minimumWidth, scoped GifPixels<TPixel> pixels, GifFirstImageReadMode mode)
        where TPixel : unmanaged
    {
        var codes = new GifLzwCodes(blocks);
        Span<ushort> prefixes = stackalloc ushort[GifLzwDictionary.Capacity];
        Span<byte> suffixes = stackalloc byte[GifLzwDictionary.Capacity];
        Span<byte> reversed = stackalloc byte[GifLzwDictionary.Capacity];
        var recover = mode == GifFirstImageReadMode.PdfCompatible;
        var dictionary = new GifLzwDictionary(minimumWidth, prefixes, suffixes, recover);
        var foundEnd = false;
        while ((!recover || !pixels.IsComplete) && codes.TryRead(dictionary.Width, pixels.CancellationToken, out var code))
        {
            if (code == dictionary.EndCode)
            {
                foundEnd = true;
                break;
            }

            if (code == dictionary.ClearCode)
            {
                dictionary.Clear();
            }
            else
            {
                dictionary.Decode(code, reversed, ref pixels);
            }
        }

        if (recover)
        {
            pixels.FillMissingIndices();
        }
        else
        {
            RequireCompleteImage(pixels.IsComplete, foundEnd);
        }

        return codes.Finish(pixels.CancellationToken);
    }

    /// <summary>Rejects an incomplete strict GIF image.</summary>
    /// <param name="filled">Whether all declared samples were decoded.</param>
    /// <param name="foundEnd">Whether the LZW end code was read.</param>
    /// <exception cref="InvalidDataException">The GIF image data is incomplete.</exception>
    private static void RequireCompleteImage(bool filled, bool foundEnd)
    {
        if (!foundEnd)
        {
            throw new InvalidDataException("GIF image data is missing its LZW end code.");
        }

        if (!filled)
        {
            throw new InvalidDataException("GIF LZW ended before filling the image rectangle.");
        }
    }
}
