// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Djvu;

/// <summary>The supported raster chunks available for one DjVu page.</summary>
/// <param name="Background">The JPEG background, if present.</param>
/// <param name="Foreground">The JPEG foreground, if present.</param>
/// <param name="Mask">The Group 4 selection mask, if present.</param>
internal readonly record struct DjvuLayers(DjvuChunk Background, DjvuChunk Foreground, DjvuChunk Mask)
{
    /// <summary>The INFO chunk identifier.</summary>
    private const uint Information = 0x494E464F;

    /// <summary>The full INFO record length in DjVu version 3.</summary>
    private const int InformationLength = 10;

    /// <summary>The BGjp chunk identifier.</summary>
    private const uint BackgroundJpeg = 0x42476A70;

    /// <summary>The FGjp chunk identifier.</summary>
    private const uint ForegroundJpeg = 0x46476A70;

    /// <summary>The Smmr chunk identifier.</summary>
    private const uint CcittGroupFour = 0x536D6D72;

    /// <summary>The BG44 wavelet background chunk identifier.</summary>
    private const uint BackgroundWavelet = 0x42473434;

    /// <summary>The FG44 wavelet foreground chunk identifier.</summary>
    private const uint ForegroundWavelet = 0x46473434;

    /// <summary>The Sjbz symbol-coded mask chunk identifier.</summary>
    private const uint Jbig2Mask = 0x536A627A;

    /// <summary>The FGbz symbol palette chunk identifier.</summary>
    private const uint Jbig2Palette = 0x4647627A;

    /// <summary>The INCL shared component reference chunk identifier.</summary>
    private const uint Include = 0x494E434C;

    /// <summary>Reads the first INFO chunk and the stored dimensions.</summary>
    /// <param name="source">The document truncated to the selected page form.</param>
    /// <param name="page">The selected page form.</param>
    /// <returns>The stored dimensions and the child chunk offset.</returns>
    /// <exception cref="InvalidDataException">The first chunk lacks a complete INFO header or declares a zero dimension.</exception>
    internal static DjvuPageInformation ReadInformation(ReadOnlySpan<byte> source, DjvuChunk page)
    {
        var information = DjvuChunk.Read(source, page.Offset + sizeof(uint));
        if (information.Identifier != Information || information.Length < InformationLength)
        {
            throw new InvalidDataException("The first chunk of a DjVu page must contain a complete INFO header.");
        }

        var payload = source[information.Offset..];
        var width = BinaryPrimitives.ReadUInt16BigEndian(payload);
        var height = BinaryPrimitives.ReadUInt16BigEndian(payload[sizeof(ushort)..]);
        if (width == 0 || height == 0)
        {
            throw new InvalidDataException("The DjVu page dimensions are zero.");
        }

        return new(new(width, height), information.GetNextOffset(source));
    }

    /// <summary>Finds the raster contributions without reading annotations or text.</summary>
    /// <param name="source">The document truncated to the selected page form.</param>
    /// <param name="start">The first chunk after INFO.</param>
    /// <param name="cancellationToken">Cancels chunk discovery.</param>
    /// <returns>The layers to composite.</returns>
    internal static DjvuLayers Read(ReadOnlySpan<byte> source, int start, CancellationToken cancellationToken)
    {
        var layers = default(DjvuLayers);
        for (var offset = start; offset < source.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunk = DjvuChunk.Read(source, offset);
            layers = layers.Add(chunk);
            offset = chunk.GetNextOffset(source);
        }

        layers.Validate();
        return layers;
    }

    /// <summary>Checks that a raster layer is unique and nonempty.</summary>
    /// <param name="current">The existing chunk, if present.</param>
    /// <param name="chunk">The candidate to record.</param>
    /// <returns>The validated replacement.</returns>
    /// <exception cref="InvalidDataException">The candidate is empty or the layer is already present.</exception>
    private static DjvuChunk ReadUnique(DjvuChunk current, DjvuChunk chunk) =>
        current.Length == 0 && chunk.Length != 0
            ? chunk
            : throw new InvalidDataException("A DjVu raster chunk is empty or duplicated.");

    /// <summary>Records a supported layer or rejects a known unsupported image contribution.</summary>
    /// <param name="chunk">One child of the page form.</param>
    /// <returns>The updated layer set.</returns>
    /// <exception cref="InvalidDataException">The chunk duplicates INFO or contains an empty or duplicated raster layer.</exception>
    /// <exception cref="NotSupportedException">The chunk uses unsupported raster coding or references a shared component.</exception>
    private DjvuLayers Add(DjvuChunk chunk) =>
        chunk.Identifier switch
        {
            BackgroundJpeg => this with { Background = ReadUnique(Background, chunk) },
            ForegroundJpeg => this with { Foreground = ReadUnique(Foreground, chunk) },
            CcittGroupFour => this with { Mask = ReadUnique(Mask, chunk) },
            BackgroundWavelet or ForegroundWavelet => throw new NotSupportedException("DjVu IW44 colour layers are not supported."),
            Jbig2Mask or Jbig2Palette => throw new NotSupportedException("DjVu JB2 symbol masks and palettes are not supported."),
            Include => throw new NotSupportedException("DjVu shared components are not supported for raster decoding."),
            Information => throw new InvalidDataException("A DjVu page cannot contain a second INFO chunk."),
            _ => this,
        };

    /// <summary>Rejects conflicting raster chunks and incomplete foregrounds.</summary>
    /// <exception cref="InvalidDataException">A page without a mask has no background or has an unmasked foreground.</exception>
    private void Validate()
    {
        if (Mask.Length == 0 && (Background.Length == 0 || Foreground.Length != 0))
        {
            throw new InvalidDataException("The DjVu page is missing a required raster layer.");
        }
    }
}
