// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Avif;
using HyperCodecs.Images.Dcx;
using HyperCodecs.Images.Djvu;
using HyperCodecs.Images.Emf;
using HyperCodecs.Images.Eps;
using HyperCodecs.Images.IffIlbm;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Images.JpegXl;
using HyperCodecs.Images.JpegXr;
using HyperCodecs.Images.JpegXs;
using HyperCodecs.Images.Netpbm;
using HyperCodecs.Images.OpenExr;
using HyperCodecs.Images.Pcx;
using HyperCodecs.Images.Pict;
using HyperCodecs.Images.Psd;
using HyperCodecs.Images.Qoi;
using HyperCodecs.Images.Sgi;
using HyperCodecs.Images.SunRaster;
using HyperCodecs.Images.Tga;
using HyperCodecs.Images.Wmf;
using HyperCodecs.Images.Xpm;

namespace HyperCodecs.Images;

/// <summary>Dispatches less common raster files after the main format signatures have been ruled out.</summary>
internal static class LegacyRasterImages
{
    /// <summary>Reads the dimensions of a recognised file.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The dimensions in pixels.</returns>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        GetBitmapSize(source, cancellationToken) ?? GetContainerSize(source, cancellationToken)
        ?? GetAdditionalSize(source, cancellationToken) ?? GetFallbackSize(source, cancellationToken);

    /// <summary>Decodes a recognised file into straight-alpha RGBA8.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="destination">The caller's output buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions in pixels.</returns>
    internal static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken) =>
        DecodeBitmap(source.Span, destination, cancellationToken) ?? DecodeContainer(source, destination, cancellationToken)
        ?? DecodeAdditional(source, destination, cancellationToken) ?? DecodeFallback(source, destination, cancellationToken);

    /// <summary>Reads a legacy bitmap, scientific image or texture header.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The dimensions, or no value if none of these signatures match.</returns>
    private static ImageSize? GetBitmapSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        if (QoiImage.Matches(source))
        {
            return QoiImage.GetSize(source);
        }

        if (PcxImage.Matches(source))
        {
            return PcxImage.GetSize(source, cancellationToken);
        }

        if (SgiHeader.Matches(source))
        {
            return SgiHeader.Read(source, cancellationToken).Size;
        }

        if (SunRasterHeader.Matches(source))
        {
            return SunRasterHeader.Read(source, cancellationToken).Size;
        }

        if (FitsImages.Matches(source))
        {
            return FitsImages.GetSize(source, cancellationToken);
        }

        if (DdsImages.Matches(source))
        {
            return DdsImages.GetSize(source, cancellationToken);
        }

        if (KtxImages.Matches(source))
        {
            return KtxImages.GetSize(source, cancellationToken);
        }

        return NetpbmHeader.Matches(source) ? NetpbmImage.GetSize(source, cancellationToken) : null;
    }

    /// <summary>Decodes a supported bitmap with a distinct file signature.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="destination">The caller's RGBA8 output buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions, or no value if none of these signatures match.</returns>
    private static ImageSize? DecodeBitmap(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        if (QoiImage.Matches(source))
        {
            return QoiImage.Decode(source, destination, cancellationToken);
        }

        if (PcxImage.Matches(source))
        {
            return PcxImage.Decode(source, destination, cancellationToken);
        }

        if (SgiHeader.Matches(source))
        {
            return SgiImage.Decode(source, destination, cancellationToken);
        }

        if (SunRasterHeader.Matches(source))
        {
            return SunRasterImage.Decode(source, destination, cancellationToken);
        }

        if (FitsImages.Matches(source))
        {
            return FitsImages.Decode(source, destination, cancellationToken);
        }

        if (DdsImages.Matches(source))
        {
            return DdsImages.Decode(source, destination, cancellationToken);
        }

        if (KtxImages.Matches(source))
        {
            return KtxImages.Decode(source, destination, cancellationToken);
        }

        return NetpbmHeader.Matches(source) ? NetpbmImage.Decode(source, destination, cancellationToken) : null;
    }

    /// <summary>Reads the dimensions from an icon, paged file, or other raster container.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The dimensions, or no value if the container is not recognised.</returns>
    private static ImageSize? GetContainerSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        if (IcoImages.Matches(source))
        {
            return IcoImages.GetDefaultSize(source, cancellationToken);
        }

        if (CursorImages.Matches(source))
        {
            return CursorImages.GetDefaultSize(source, cancellationToken);
        }

        if (IlbmChunks.Matches(source))
        {
            return IlbmChunks.Read(source, cancellationToken).Header.Size;
        }

        if (DcxPageTable.Matches(source))
        {
            return DcxImages.GetSize(source, 0, cancellationToken);
        }

        if (DjvuContainer.Matches(source))
        {
            return DjvuImages.GetSize(source, 0, cancellationToken);
        }

        if (OpenExrHeader.Matches(source))
        {
            return OpenExrImages.GetSize(source, cancellationToken);
        }

        return JpegXrImage.Matches(source) ? JpegXrImage.GetSize(source, cancellationToken) : null;
    }

    /// <summary>Decodes the selected image or first page from a raster container.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="destination">The caller's RGBA8 output buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions, or no value if the container is not recognised.</returns>
    private static ImageSize? DecodeContainer(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var bytes = source.Span;
        if (IcoImages.Matches(bytes))
        {
            return IcoImages.DecodeDefault(source, destination, cancellationToken);
        }

        if (CursorImages.Matches(bytes))
        {
            return CursorImages.DecodeDefault(source, destination, cancellationToken);
        }

        if (IlbmChunks.Matches(bytes))
        {
            return IlbmImage.Decode(bytes, destination, cancellationToken);
        }

        if (DcxPageTable.Matches(bytes))
        {
            return DcxImages.Decode(source, 0, destination, cancellationToken);
        }

        if (DjvuContainer.Matches(bytes))
        {
            return DjvuImages.Decode(source, 0, destination, cancellationToken);
        }

        if (OpenExrHeader.Matches(bytes))
        {
            return OpenExrImage.DecodeRedGreenBlueAlpha8(source, destination, cancellationToken);
        }

        return JpegXrImage.Matches(bytes) ? JpegXrImage.Decode(bytes, destination, cancellationToken) : null;
    }

    /// <summary>Reads dimensions from specialised JPEG codestreams, bilevel documents, and artwork files.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The dimensions, or no value if none of these signatures match.</returns>
    private static ImageSize? GetAdditionalSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        if (Jpeg2000Image.Matches(source))
        {
            return Jpeg2000Image.GetSize(source, cancellationToken);
        }

        if (JpegXlImage.Matches(source))
        {
            return JpegXlImage.GetSize(source, cancellationToken);
        }

        if (JpegXsHeader.Matches(source))
        {
            return JpegXsHeader.Read(source, cancellationToken).Picture.Size;
        }

        if (PsdHeader.Matches(source))
        {
            return PsdHeader.Read(source, cancellationToken).Size;
        }

        if (EmfHeader.Matches(source))
        {
            return EmfImages.GetSize(source, cancellationToken);
        }

        if (Jbig2SegmentReader.Matches(source))
        {
            return Jbig2Images.GetSize(source, 1, cancellationToken);
        }

        return EpsContainer.Matches(source) ? EpsImages.GetSize(source, cancellationToken) : null;
    }

    /// <summary>Decodes specialised JPEG codestreams, bilevel documents, and artwork files.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="destination">The caller's RGBA8 output buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions, or no value if none of these signatures match.</returns>
    private static ImageSize? DecodeAdditional(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var bytes = source.Span;
        if (Jpeg2000Image.Matches(bytes))
        {
            return Jpeg2000Image.Decode(source, destination, cancellationToken);
        }

        if (JpegXlImage.Matches(bytes))
        {
            return JpegXlImage.Decode(source, destination, cancellationToken);
        }

        if (JpegXsHeader.Matches(bytes))
        {
            return JpegXsImage.Decode(bytes, destination, cancellationToken);
        }

        if (PsdHeader.Matches(bytes))
        {
            return PsdImage.Decode(source, destination, cancellationToken);
        }

        if (EmfHeader.Matches(bytes))
        {
            return EmfImages.Decode(bytes, destination, cancellationToken);
        }

        if (Jbig2SegmentReader.Matches(bytes))
        {
            return Jbig2Images.Decode(bytes, 1, destination, cancellationToken);
        }

        return EpsContainer.Matches(bytes) ? EpsImages.Decode(source, destination, cancellationToken) : null;
    }

    /// <summary>Checks for AVIF and formats with contextual, offset-based, or absent signature bytes.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The image dimensions.</returns>
    /// <exception cref="NotSupportedException">No supported format matches the source.</exception>
    private static ImageSize GetFallbackSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        if (AvifBoxes.Matches(source, cancellationToken))
        {
            return AvifImages.GetSize(source, cancellationToken);
        }

        if (XbmImages.Matches(source, cancellationToken))
        {
            return XbmImages.GetInformation(source, cancellationToken).Size;
        }

        if (XpmImage.Matches(source))
        {
            return XpmImage.GetSize(source, cancellationToken);
        }

        if (IsPict(source))
        {
            return PictImage.GetSize(source, cancellationToken);
        }

        if (WmfImage.IsMatch(source))
        {
            return WmfImage.ReadSize(source, cancellationToken);
        }

        return TgaImage.Matches(source)
            ? TgaImage.GetSize(source, cancellationToken)
            : throw new NotSupportedException("Unrecognised raster image format.");
    }

    /// <summary>Decodes AVIF and formats with contextual, offset-based, or absent signature bytes.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="destination">The caller's RGBA8 output buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The image dimensions.</returns>
    /// <exception cref="NotSupportedException">No supported format matches the source.</exception>
    private static ImageSize DecodeFallback(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var bytes = source.Span;
        if (AvifBoxes.Matches(bytes, cancellationToken))
        {
            return AvifImages.Decode(bytes, destination, cancellationToken);
        }

        if (XbmImages.Matches(bytes, cancellationToken))
        {
            return XbmImages.Decode(bytes, destination, cancellationToken).Size;
        }

        if (XpmImage.Matches(bytes))
        {
            return XpmImage.Decode(bytes, destination, cancellationToken);
        }

        if (IsPict(bytes))
        {
            return PictImage.Decode(source, destination, cancellationToken);
        }

        if (WmfImage.IsMatch(bytes))
        {
            var size = WmfImage.ReadSize(bytes, cancellationToken);
            WmfImage.RenderRedGreenBlueAlpha32(bytes, size.Width, size.Height, destination, cancellationToken);
            return size;
        }

        return TgaImage.Matches(bytes)
            ? TgaImage.Decode(bytes, destination, cancellationToken)
            : throw new NotSupportedException("Unrecognised raster image format.");
    }

    /// <summary>Recognizes PICT without giving an offset-based version marker precedence over a leading WMF signature.</summary>
    /// <param name="source">The encoded file.</param>
    /// <returns>Whether the file should be routed to the PICT reader.</returns>
    private static bool IsPict(ReadOnlySpan<byte> source) => PictImage.Matches(source) && !WmfHeader.IsPlaceable(source);
}
