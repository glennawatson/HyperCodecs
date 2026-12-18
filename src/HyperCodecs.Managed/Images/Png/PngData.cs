// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The chunks needed to reconstruct PNG pixels.</summary>
/// <param name="Palette">The palette chunk if present.</param>
/// <param name="Transparency">The transparency chunk if present.</param>
/// <param name="First">The first nonempty IDAT chunk.</param>
/// <param name="CompressedLength">The total byte count of the IDAT payloads.</param>
internal readonly record struct PngData(PngChunk Palette, PngChunk Transparency, PngChunk First, int CompressedLength)
{
    /// <summary>The largest possible palette in a PNG.</summary>
    internal const int MaximumPaletteEntries = 256;

    /// <summary>The number of color samples in each palette entry.</summary>
    internal const int PaletteStride = 3;

    /// <summary>Reads the remaining chunks after IHDR.</summary>
    /// <param name="source">The encoded PNG.</param>
    /// <param name="position">The next chunk boundary.</param>
    /// <param name="header">The validated IHDR layout.</param>
    /// <param name="cancellationToken">Cancels chunk validation.</param>
    /// <returns>The image data and palette chunks.</returns>
    /// <exception cref="InvalidDataException">The image chunks do not match the declared colour type.</exception>
    internal static PngData Read(ReadOnlySpan<byte> source, int position, PngHeader header, CancellationToken cancellationToken)
    {
        var palette = default(PngChunk);
        var transparency = default(PngChunk);
        var chunk = PngChunk.Read(source, ref position, cancellationToken);
        while (chunk.Type != PngChunk.ImageData)
        {
            ReadBeforeImage(chunk, header, ref palette, ref transparency);
            chunk = PngChunk.Read(source, ref position, cancellationToken);
        }

        if (header.Color == PngHeader.Indexed && palette.Length == 0)
        {
            throw new InvalidDataException("Indexed PNG has no palette.");
        }

        var first = chunk;
        var length = 0;
        do
        {
            if (length == 0)
            {
                first = chunk;
            }

            length += chunk.Length;
            chunk = PngChunk.Read(source, ref position, cancellationToken);
        }
        while (chunk.Type == PngChunk.ImageData);

        ReadAfterImage(source, position, chunk, cancellationToken);
        return new(palette, transparency, first, length);
    }

    /// <summary>Validates chunks that may precede the image data.</summary>
    /// <param name="chunk">The current chunk.</param>
    /// <param name="header">The image sample layout.</param>
    /// <param name="palette">The palette found so far.</param>
    /// <param name="transparency">The transparency found so far.</param>
    /// <exception cref="InvalidDataException">An unexpected critical chunk appears before the image data.</exception>
    private static void ReadBeforeImage(PngChunk chunk, PngHeader header, ref PngChunk palette, ref PngChunk transparency)
    {
        switch (chunk.Type)
        {
            case PngChunk.Palette:
            {
                ValidatePalette(chunk.Length, header, palette.Type, transparency.Type);
                palette = chunk;
                break;
            }

            case PngChunk.Transparency:
            {
                ValidateTransparency(chunk.Length, header.Color, palette.Length / PaletteStride, transparency.Type);
                transparency = chunk;
                break;
            }

            default:
            {
                if (!chunk.IsAncillary)
                {
                    throw new InvalidDataException("Invalid or unexpected PNG chunk before IDAT.");
                }

                break;
            }
        }
    }

    /// <summary>Checks the PLTE ordering, length and colour type.</summary>
    /// <param name="length">The length of the palette data.</param>
    /// <param name="header">The image layout.</param>
    /// <param name="previousPalette">The previous palette chunk type, or zero.</param>
    /// <param name="previousTransparency">The previous transparency chunk type, or zero.</param>
    /// <exception cref="InvalidDataException">The palette is misplaced or has an invalid length or colour type.</exception>
    private static void ValidatePalette(int length, PngHeader header, uint previousPalette, uint previousTransparency)
    {
        var capacity = header.Color == PngHeader.Indexed ? 1 << header.Depth : MaximumPaletteEntries;
        if (length == 0 || length % PaletteStride != 0 || length / PaletteStride > capacity
            || previousPalette != 0 || previousTransparency != 0 || header.Color is PngHeader.Gray or PngHeader.GrayAlpha)
        {
            throw new InvalidDataException("Invalid or misplaced PNG palette.");
        }
    }

    /// <summary>Checks the tRNS length and placement for the colour type.</summary>
    /// <param name="length">The length of the transparency data.</param>
    /// <param name="color">The colour type.</param>
    /// <param name="paletteEntries">The number of preceding palette entries.</param>
    /// <param name="previousTransparency">The previous transparency chunk type, or zero.</param>
    /// <exception cref="InvalidDataException">The transparency chunk is misplaced or has an invalid length or colour type.</exception>
    private static void ValidateTransparency(int length, int color, int paletteEntries, uint previousTransparency)
    {
        var valid = color switch
        {
            PngHeader.Gray => length == sizeof(ushort),
            PngHeader.RedGreenBlue => length == PaletteStride * sizeof(ushort),
            PngHeader.Indexed => length <= paletteEntries && paletteEntries > 0,
            _ => false,
        };
        if (!valid || previousTransparency != 0)
        {
            throw new InvalidDataException("Invalid or misplaced PNG transparency.");
        }
    }

    /// <summary>Validates the remaining chunks and IEND.</summary>
    /// <param name="source">The encoded PNG.</param>
    /// <param name="position">The next chunk boundary.</param>
    /// <param name="chunk">The first chunk after IDAT.</param>
    /// <param name="cancellationToken">Cancels chunk validation.</param>
    /// <exception cref="InvalidDataException">A chunk is misplaced or the image does not end with IEND.</exception>
    private static void ReadAfterImage(ReadOnlySpan<byte> source, int position, PngChunk chunk, CancellationToken cancellationToken)
    {
        while (chunk.Type != PngChunk.End)
        {
            if (!chunk.IsAncillary || chunk.Type == PngChunk.Transparency)
            {
                throw new InvalidDataException("Unexpected PNG chunk after IDAT.");
            }

            chunk = PngChunk.Read(source, ref position, cancellationToken);
        }

        if (chunk.Length != 0 || position != source.Length)
        {
            throw new InvalidDataException("Invalid PNG end chunk.");
        }
    }
}
