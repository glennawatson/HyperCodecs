// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>A raster file format available for writing.</summary>
public enum ImageFileFormat
{
    /// <summary>No recognized output format.</summary>
    Unknown = 0,

    /// <summary>A 24-bit Windows bitmap for opaque pixels, or a 32-bit bitmap with straight alpha.</summary>
    Bmp = 1,

    /// <summary>A Netpbm portable arbitrary map with straight alpha.</summary>
    Pam = 2,

    /// <summary>A Netpbm portable pixmap without alpha.</summary>
    Ppm = 3,

    /// <summary>An uncompressed, single-page TIFF with straight alpha.</summary>
    Tiff = 4,

    /// <summary>A Targa truecolor image with straight alpha.</summary>
    Tga = 5,

    /// <summary>A lossless PNG with straight alpha.</summary>
    Png = 6,

    /// <summary>An uncompressed Photoshop composite image.</summary>
    Psd = 7,

    /// <summary>An uncompressed Photoshop large-document composite image.</summary>
    Psb = 8,

    /// <summary>A baseline JPEG without alpha.</summary>
    Jpeg = 9,

    /// <summary>A lossless Quite OK Image with straight alpha.</summary>
    Qoi = 10,

    /// <summary>A verbatim SGI image with straight alpha.</summary>
    Sgi = 11,

    /// <summary>An uncompressed Sun raster without alpha.</summary>
    SunRaster = 12,

    /// <summary>A lossless JPEG XL codestream with straight alpha.</summary>
    JpegXl = 13,

    /// <summary>An uncompressed BigTIFF image with straight alpha.</summary>
    BigTiff = 14,

    /// <summary>A Netpbm portable bitmap.</summary>
    Pbm = 15,

    /// <summary>A Netpbm portable graymap.</summary>
    Pgm = 16,

    /// <summary>A lossless reversible JPEG 2000 file with straight alpha.</summary>
    Jp2 = 17,

    /// <summary>A lossless reversible JPEG 2000 RGB codestream.</summary>
    J2k = 18,

    /// <summary>A lossless JPEG-LS image requiring opaque samples.</summary>
    JpegLs = 19,

    /// <summary>A average-only JPEG XR image without alpha.</summary>
    JpegXr = 20,

    /// <summary>A GIF with up to 256 palette entries and binary transparency.</summary>
    Gif = 21,

    /// <summary>A linear, premultiplied FLOAT OpenEXR image.</summary>
    OpenExr = 22,

    /// <summary>An X11 bitmap.</summary>
    Xbm = 23,

    /// <summary>An XPM with binary transparency.</summary>
    Xpm = 24,

    /// <summary>A PackBits-compressed Photoshop composite image.</summary>
    PsdPackBits = 25,

    /// <summary>A PackBits-compressed Photoshop large-document composite image.</summary>
    PsbPackBits = 26,

    /// <summary>A run-length-encoded Targa image with straight alpha.</summary>
    TgaRunLength = 27,

    /// <summary>A lossless predictive JPEG image without alpha.</summary>
    JpegLossless = 28,

    /// <summary>A three-plane RGB PCX file.</summary>
    Pcx = 29,

    /// <summary>A single-image Windows icon.</summary>
    Ico = 30,

    /// <summary>A single-image Windows cursor with its hotspot at the top-left pixel.</summary>
    Cur = 31,

    /// <summary>A BGR enhanced metafile without alpha.</summary>
    Emf = 32,

    /// <summary>An RGB Encapsulated PostScript image without alpha.</summary>
    Eps = 33,

    /// <summary>An IFF interleaved bitmap with RGB and binary transparency.</summary>
    Ilbm = 34,

    /// <summary>A monochrome, single-plane JBIG image requiring opaque black and white input.</summary>
    Jbig = 35,

    /// <summary>A single-page JBIG2 image using a Group 4 region.</summary>
    Jbig2 = 36,

    /// <summary>A bilevel DjVu page requiring opaque black and white input.</summary>
    Djvu = 37,

    /// <summary>A Macintosh PICT 2 image without alpha.</summary>
    Pict = 38,

    /// <summary>An SVG document with one embedded lossless PNG.</summary>
    Svg = 39,

    /// <summary>A Radiance RGBE image without alpha.</summary>
    Radiance = 40,

    /// <summary>An EMF+ bitmap metafile with straight alpha.</summary>
    EmfPlus = 41,

    /// <summary>A placeable WMF bitmap metafile without alpha.</summary>
    Wmf = 42,

    /// <summary>A lossless WebP still image with straight alpha.</summary>
    Webp = 43,

    /// <summary>An opaque grayscale AVIF still image with up to eight luma values per coded tile.</summary>
    Avif = 44,

    /// <summary>A FITS primary image with opaque, eight-bit grayscale samples.</summary>
    Fits = 45,

    /// <summary>A single-level, uncompressed DDS texture with straight alpha.</summary>
    Dds = 46,

    /// <summary>A single-level KTX 1 RGBA8 texture.</summary>
    Ktx = 47,

    /// <summary>A single-level KTX 2 RGBA8 texture.</summary>
    Ktx2 = 48,

    /// <summary>A plain ASCII PBM bitmap (P1).</summary>
    PbmPlain = 49,

    /// <summary>A plain ASCII PGM grayscale image (P2).</summary>
    PgmPlain = 50,

    /// <summary>A plain ASCII PPM colour image (P3).</summary>
    PpmPlain = 51,

    /// <summary>A gzip-compressed SVG document with one embedded PNG.</summary>
    Svgz = 52,

    /// <summary>A single-page DCX file containing a 24-bit PCX image.</summary>
    Dcx = 53,
}
