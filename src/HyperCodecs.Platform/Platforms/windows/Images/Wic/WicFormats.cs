// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Platform.Imaging.Windows;

/// <summary>Selects Microsoft WIC classes without considering third-party registrations.</summary>
internal static class WicFormats
{
    /// <summary>The straight RGBA format requested from the default Windows converter.</summary>
    internal static readonly Guid RedGreenBlueAlpha = new("f5c7ad2d-6a8d-43dd-a7a8-a29935261ae9");

    /// <summary>The Windows PNG decoder for Windows 8 and later.</summary>
    private static readonly Guid PngDecoder = new("e018945b-aa86-4008-9bd4-6777a1e40c11");

    /// <summary>The Windows JPEG decoder.</summary>
    private static readonly Guid JpegDecoder = new("9456a480-e88b-43ea-9e73-0b2d9b71b1ca");

    /// <summary>The Windows TIFF decoder.</summary>
    private static readonly Guid TiffDecoder = new("b54e85d9-fe23-499f-8b88-6acea713752b");

    /// <summary>The Windows GIF decoder.</summary>
    private static readonly Guid GifDecoder = new("381dda3c-9ce9-4834-a23e-1f98f8fc52be");

    /// <summary>The Windows bitmap decoder.</summary>
    private static readonly Guid BmpDecoder = new("6b462062-7cbf-400d-9fdb-813dd10f2778");

    /// <summary>The Windows icon decoder.</summary>
    private static readonly Guid IcoDecoder = new("c61bfcdf-2e0f-4aad-a8d7-e06bafebcdfe");

    /// <summary>The Windows PNG encoder.</summary>
    private static readonly Guid PngEncoder = new("27949969-876a-41d7-9447-568f6a35a4dc");

    /// <summary>The Windows JPEG encoder.</summary>
    private static readonly Guid JpegEncoder = new("1a34f5c1-4a5a-46dc-b644-1f4567e7a676");

    /// <summary>The Windows TIFF encoder.</summary>
    private static readonly Guid TiffEncoder = new("0131be10-2001-4c5f-a9b0-cc88fab64ce8");

    /// <summary>The straight BGRA format accepted by the Windows PNG and TIFF encoders.</summary>
    private static readonly Guid Bgra = new("6fddc324-4e03-4bfe-b185-3d77768dc90f");

    /// <summary>The opaque BGR format accepted by the Windows JPEG encoder.</summary>
    private static readonly Guid Bgr = new("6fddc324-4e03-4bfe-b185-3d77768dc90c");

    /// <summary>Gets the PNG datastream signature (PNG, second edition, §5.2).</summary>
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Gets the JPEG Start of Image and next marker prefix (Recommendation T.81, Annex B).</summary>
    private static ReadOnlySpan<byte> JpegSignature => [0xFF, 0xD8, 0xFF];

    /// <summary>Gets the Windows icon directory signature (ICONDIR).</summary>
    private static ReadOnlySpan<byte> IcoSignature => [0x00, 0x00, 0x01, 0x00];

    /// <summary>Maps supported file signatures directly to SDK decoder CLSIDs.</summary>
    /// <param name="source">The encoded image prefix.</param>
    /// <param name="decoder">The decoder class when the prefix is recognized.</param>
    /// <returns>Whether a built-in decoder supports the signature.</returns>
    internal static bool TryGetDecoder(ReadOnlySpan<byte> source, out Guid decoder)
    {
        decoder = source switch
        {
            _ when source.StartsWith(PngSignature) => PngDecoder,
            _ when source.StartsWith(JpegSignature) => JpegDecoder,
            _ when source.StartsWith("BM"u8) => BmpDecoder,
            _ when source.StartsWith(IcoSignature) => IcoDecoder,
            _ when source.StartsWith("GIF87a"u8) || source.StartsWith("GIF89a"u8) => GifDecoder,
            _ when source.StartsWith("II*\0"u8) || source.StartsWith("MM\0*"u8) => TiffDecoder,
            _ => default,
        };
        return decoder != Guid.Empty;
    }

    /// <summary>Looks up an encoder that accepts the pixel representation needed by that format.</summary>
    /// <param name="format">The requested output format.</param>
    /// <param name="encoding">The class, pixel format and pixel width when supported.</param>
    /// <returns>Whether the backend writes the format.</returns>
    internal static bool TryGetEncoder(ImageFileFormat format, out WicEncoding encoding)
    {
        const int BgrBytes = 3;
        encoding = format switch
        {
            ImageFileFormat.Png => new(PngEncoder, Bgra, sizeof(uint)),
            ImageFileFormat.Tiff => new(TiffEncoder, Bgra, sizeof(uint)),
            ImageFileFormat.Jpeg => new(JpegEncoder, Bgr, BgrBytes),
            _ => default,
        };
        return encoding.ClassIdentifier != Guid.Empty;
    }
}
