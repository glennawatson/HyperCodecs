// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;
using HyperCodecs.Images.Avif;
using HyperCodecs.Images.Bmp;
using HyperCodecs.Images.Dcx;
using HyperCodecs.Images.Djvu;
using HyperCodecs.Images.Emf;
using HyperCodecs.Images.EmfPlus;
using HyperCodecs.Images.Eps;
using HyperCodecs.Images.Gif;
using HyperCodecs.Images.IffIlbm;
using HyperCodecs.Images.Jbig;
using HyperCodecs.Images.Jbig2;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Images.JpegLs;
using HyperCodecs.Images.JpegXl;
using HyperCodecs.Images.JpegXr;
using HyperCodecs.Images.Netpbm;
using HyperCodecs.Images.OpenExr;
using HyperCodecs.Images.Pcx;
using HyperCodecs.Images.Pict;
using HyperCodecs.Images.Png;
using HyperCodecs.Images.Psd;
using HyperCodecs.Images.Qoi;
using HyperCodecs.Images.Radiance;
using HyperCodecs.Images.Sgi;
using HyperCodecs.Images.SunRaster;
using HyperCodecs.Images.Svg;
using HyperCodecs.Images.Tga;
using HyperCodecs.Images.Tiff;
using HyperCodecs.Images.Webp;
using HyperCodecs.Images.Wmf;
using HyperCodecs.Images.Xbm;
using HyperCodecs.Images.Xpm;

namespace HyperCodecs.Images;

/// <summary>Writes managed raster formats from packed RGBA8 pixels.</summary>
public static class ImageEncoders
{
    /// <summary>The maximum registered extension length, excluding the optional dot.</summary>
    private const int MaximumExtensionLength = 7;

    /// <summary>The managed writers and their file extensions without a leading dot.</summary>
    private static readonly ImageEncoding[] Encodings =
    [
        new(ImageFileFormat.Bmp, BmpEncoder.EncodeSmallest, ["bmp"]),
        new(ImageFileFormat.Pam, NetpbmEncoder.EncodePam, ["pam"]),
        new(ImageFileFormat.Ppm, NetpbmEncoder.EncodePpm, ["ppm"]),
        new(ImageFileFormat.Tiff, TiffEncoder.Encode, ["tif", "tiff"]),
        new(ImageFileFormat.Tga, TgaEncoder.Encode, ["tga"]),
        new(ImageFileFormat.Png, PngEncoder.Encode, ["png"]),
        new(ImageFileFormat.Psd, PsdEncoder.EncodePsd, ["psd"]),
        new(ImageFileFormat.Psb, PsdEncoder.EncodePsb, ["psb"]),
        new(ImageFileFormat.Jpeg, JpegEncoder.Encode, ["jpeg", "jpg", "jpe", "jfif"]),
        new(ImageFileFormat.Qoi, QoiEncoder.Encode, ["qoi"]),
        new(ImageFileFormat.Sgi, SgiEncoder.Encode, ["sgi", "rgb", "rgba"]),
        new(ImageFileFormat.SunRaster, SunRasterEncoder.Encode, ["ras", "sun"]),
        new(ImageFileFormat.JpegXl, JpegXlEncoder.Encode, ["jxl"]),
        new(ImageFileFormat.BigTiff, BigTiffEncoder.Encode, ["btf", "tf8", "bigtiff"]),
        new(ImageFileFormat.Pbm, NetpbmEncoder.EncodePbm, ["pbm"]),
        new(ImageFileFormat.Pgm, NetpbmEncoder.EncodePgm, ["pgm"]),
        new(ImageFileFormat.Jp2, Jpeg2000Encoder.EncodeJp2, ["jp2"]),
        new(ImageFileFormat.J2k, Jpeg2000Encoder.EncodeCodestream, ["j2k", "j2c"]),
        new(ImageFileFormat.JpegLs, JpegLsEncoder.Encode, ["jls"]),
        new(ImageFileFormat.JpegXr, JpegXrEncoder.Encode, ["jxr", "wdp", "hdp"]),
        new(ImageFileFormat.Gif, GifEncoder.Encode, ["gif"]),
        new(ImageFileFormat.OpenExr, OpenExrEncoder.Encode, ["exr"]),
        new(ImageFileFormat.Xbm, XbmEncoder.Encode, ["xbm"]),
        new(ImageFileFormat.Xpm, XpmEncoder.Encode, ["xpm"]),
        new(ImageFileFormat.PsdPackBits, PsdEncoder.EncodePsdPackBits, []),
        new(ImageFileFormat.PsbPackBits, PsdEncoder.EncodePsbPackBits, []),
        new(ImageFileFormat.TgaRunLength, TgaEncoder.EncodeRunLength, []),
        new(ImageFileFormat.JpegLossless, JpegLosslessEncoder.Encode, []),
        new(ImageFileFormat.Pcx, PcxEncoder.Encode, ["pcx"]),
        new(ImageFileFormat.Ico, IcoEncoder.Encode, ["ico"]),
        new(ImageFileFormat.Cur, EncodeCursor, ["cur"]),
        new(ImageFileFormat.Emf, EmfEncoder.Encode, ["emf"]),
        new(ImageFileFormat.Eps, EpsEncoder.Encode, ["eps", "epsf"]),
        new(ImageFileFormat.Ilbm, IlbmEncoder.Encode, ["ilbm", "lbm"]),
        new(ImageFileFormat.Jbig, JbigEncoder.Encode, ["jbg", "jbig", "bie"]),
        new(ImageFileFormat.Jbig2, Jbig2Encoder.Encode, ["jb2", "jbig2"]),
        new(ImageFileFormat.Djvu, DjvuEncoder.Encode, ["djvu", "djv"]),
        new(ImageFileFormat.Pict, PictEncoder.Encode, ["pict", "pct"]),
        new(ImageFileFormat.Svg, SvgEncoder.Encode, ["svg"]),
        new(ImageFileFormat.Radiance, RadianceEncoder.EncodeRedGreenBlueAlpha, ["hdr", "pic", "rgbe"]),
        new(ImageFileFormat.EmfPlus, EmfPlusEncoder.Encode, ["emfplus"]),
        new(ImageFileFormat.Wmf, WmfEncoder.Encode, ["wmf"]),
        new(ImageFileFormat.Webp, WebpEncoder.Encode, ["webp"]),
        new(ImageFileFormat.Avif, AvifEncoder.Encode, ["avif"]),
        new(ImageFileFormat.Fits, FitsImages.Encode, ["fits", "fit", "fts"]),
        new(ImageFileFormat.Dds, DdsImages.Encode, ["dds"]),
        new(ImageFileFormat.Ktx, KtxImages.EncodeVersion1, ["ktx"]),
        new(ImageFileFormat.Ktx2, KtxImages.EncodeVersion2, ["ktx2"]),
        new(ImageFileFormat.PbmPlain, NetpbmPlainEncoder.EncodePbm, []),
        new(ImageFileFormat.PgmPlain, NetpbmPlainEncoder.EncodePgm, []),
        new(ImageFileFormat.PpmPlain, NetpbmPlainEncoder.EncodePpm, []),
        new(ImageFileFormat.Svgz, SvgEncoder.EncodeCompressed, ["svgz"]),
        new(ImageFileFormat.Dcx, DcxEncoder.EncodeSinglePage, ["dcx"]),
    ];

    /// <summary>The writers indexed by format.</summary>
    private static readonly Dictionary<ImageFileFormat, EncodePixels> Writers = BuildWriters();

    /// <summary>The extensions indexed without case sensitivity.</summary>
    private static readonly Dictionary<string, ImageFileFormat> Extensions = BuildExtensions();

    /// <summary>Writes a packed RGBA8 image using a format's default profile.</summary>
    /// <param name="pixels">The exact packed pixels.</param>
    /// <param name="size">The dimensions in pixels.</param>
    /// <param name="destination">Receives the encoded bytes.</param>
    /// <param name="cancellationToken">Cancels the operation, potentially leaving partial output.</param>
    private delegate void EncodePixels(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken);

    /// <summary>Looks up a writable format by its case-insensitive file extension.</summary>
    /// <param name="extension">The extension with or without a leading dot.</param>
    /// <param name="format">Receives the format, or <see cref="ImageFileFormat.Unknown"/> if it is not recognized.</param>
    /// <returns>Whether the format is available for writing.</returns>
    public static bool TryGetFormat(ReadOnlySpan<char> extension, out ImageFileFormat format)
    {
        if (!extension.IsEmpty && extension[0] == '.')
        {
            extension = extension[1..];
        }

        return Extensions.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(extension, out format);
    }

    /// <summary>Looks up a writable format by its UTF-8 file extension, ignoring ASCII case.</summary>
    /// <param name="extension">The extension with or without a leading dot.</param>
    /// <param name="format">Receives the format, or <see cref="ImageFileFormat.Unknown"/> if it is not recognized.</param>
    /// <returns>Whether the format is available for writing.</returns>
    public static bool TryGetFormat(ReadOnlySpan<byte> extension, out ImageFileFormat format)
    {
        if (extension.StartsWith("."u8))
        {
            extension = extension[1..];
        }

        format = ImageFileFormat.Unknown;
        if (extension.IsEmpty || extension.Length > MaximumExtensionLength)
        {
            return false;
        }

        // All registered aliases are ASCII. Reuse the span lookup without allocating a string.
        Span<char> name = stackalloc char[MaximumExtensionLength];
        return Ascii.ToUtf16(extension, name, out var written) == OperationStatus.Done
            && Extensions.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name[..written], out format);
    }

    /// <summary>Appends an image using the default encoder for a file extension.</summary>
    /// <param name="extension">The extension with or without a leading dot.</param>
    /// <param name="pixels">The exact packed, top-down RGBA8 pixels with straight alpha.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer to receive the encoded image.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may already contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The extension is not writable, or the pixel count or dimensions are outside the supported range.</exception>
    public static void Encode(ReadOnlySpan<char> extension, ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(TryGetFormat(extension, out var format), false, nameof(extension));
        Encode(format, pixels, size, destination, cancellationToken);
    }

    /// <summary>Appends an image using the default encoder for a UTF-8 file extension.</summary>
    /// <param name="extension">The extension with or without a leading dot.</param>
    /// <param name="pixels">The exact packed, top-down RGBA8 pixels with straight alpha.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer to receive the encoded image.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may already contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The extension is not writable, or the pixel count or dimensions are outside the supported range.</exception>
    public static void Encode(ReadOnlySpan<byte> extension, ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(TryGetFormat(extension, out var format), false, nameof(extension));
        Encode(format, pixels, size, destination, cancellationToken);
    }

    /// <summary>Appends an encoded image to an output buffer writer.</summary>
    /// <param name="format">The format to write.</param>
    /// <param name="pixels">The exact packed, top-down RGBA8 pixels with straight alpha.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer to receive the encoded image.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may already contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The pixel count, dimensions, or output format is outside the supported range.</exception>
    public static void Encode(ImageFileFormat format, ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)size.Width * size.Height, int.MaxValue / (long)PixelSizes.RgbaBytes, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();
        if (!Writers.TryGetValue(format, out var encode))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "This image output format is not supported.");
        }

        encode(pixels, size, destination, cancellationToken);
    }

    /// <summary>Indexes each writer by its public format identifier.</summary>
    /// <returns>The lookup for encoding.</returns>
    private static Dictionary<ImageFileFormat, EncodePixels> BuildWriters()
    {
        Dictionary<ImageFileFormat, EncodePixels> writers = [with(Encodings.Length)];
        foreach (var entry in Encodings)
        {
            writers.Add(entry.Format, entry.Encode);
        }

        return writers;
    }

    /// <summary>Indexes each extension alias by its public format identifier.</summary>
    /// <returns>The case-insensitive lookup for format discovery.</returns>
    private static Dictionary<string, ImageFileFormat> BuildExtensions()
    {
        Dictionary<string, ImageFileFormat> extensions = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (var entry in Encodings)
        {
            foreach (var extension in entry.Extensions)
            {
                ArgumentOutOfRangeException.ThrowIfGreaterThan(extension.Length, MaximumExtensionLength);
                extensions.Add(extension, entry.Format);
            }
        }

        return extensions;
    }

    /// <summary>Writes a cursor with a top-left hotspot when none is supplied by the caller.</summary>
    /// <param name="pixels">The packed RGBA8 pixels.</param>
    /// <param name="size">The cursor dimensions.</param>
    /// <param name="destination">The writer receiving the cursor bytes.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EncodeCursor(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        CursorEncoder.Encode(pixels, new(size, 0, 0), destination, cancellationToken);

    /// <summary>A writable image format and its extension aliases.</summary>
    /// <param name="Format">The public format identifier.</param>
    /// <param name="Encode">The default encoding profile.</param>
    /// <param name="Extensions">The suffixes without a leading dot.</param>
    private readonly record struct ImageEncoding(ImageFileFormat Format, EncodePixels Encode, string[] Extensions);
}
