// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Eps;
using HyperCodecs.Images.Wmf;

namespace HyperCodecs.Images;

/// <summary>Reads EPS and EPSI previews and renders a managed subset of PostScript drawing commands.</summary>
public static class EpsImages
{
    /// <summary>Reads the outer bounding box without interpreting the artwork or decoding the preview.</summary>
    /// <param name="source">The encoded EPS image.</param>
    /// <param name="cancellationToken">Cancels reading document comments.</param>
    /// <returns>The rectangle occupied by the artwork in PostScript points.</returns>
    public static EpsBounds GetBoundingBox(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var container = EpsContainer.Read(source);
        var postScript = source[container.PostScript.Offset..container.PostScript.End];
        return EpsDocumentStructuringConventionsReader.Read(postScript, cancellationToken).Bounds;
    }

    /// <summary>Reads the TIFF or EPSI preview dimensions, or uses one pixel per drawing point for WMF and PostScript artwork.</summary>
    /// <param name="source">The encoded EPS image.</param>
    /// <param name="cancellationToken">Cancels reading the bounding box and preview layout.</param>
    /// <returns>The dimensions Decode will use.</returns>
    public static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var container = EpsContainer.Read(source);
        var postScript = source[container.PostScript.Offset..container.PostScript.End];
        var documentStructuringConventions = EpsDocumentStructuringConventionsReader.Read(postScript, cancellationToken);
        return GetRasterSize(source, container, documentStructuringConventions, cancellationToken);
    }

    /// <summary>Decodes an embedded TIFF, WMF, or EPSI preview, or renders the artwork if none is available.</summary>
    /// <param name="source">The encoded EPS image.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel in packed top-down straight-alpha RGBA order.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions of the rendered image.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="NotSupportedException">No supported preview is present and the PostScript uses unsupported operators.</exception>
    public static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var container = EpsContainer.Read(source.Span);
        var postScript = source.Span[container.PostScript.Offset..container.PostScript.End];
        var documentStructuringConventions = EpsDocumentStructuringConventionsReader.Read(postScript, cancellationToken);
        if (container.Tiff.Length != 0)
        {
            return TiffImages.Decode(source[container.Tiff.Offset..container.Tiff.End], 0, destination, cancellationToken);
        }

        var size = GetRasterSize(source.Span, container, documentStructuringConventions, cancellationToken);
        var output = GetOutput(destination, size);
        if (container.Metafile.Length != 0)
        {
            WmfImage.RenderRedGreenBlueAlpha32(source.Span[container.Metafile.Offset..container.Metafile.End], size.Width, size.Height, output, cancellationToken);
        }
        else if (documentStructuringConventions.Preview.Data.Length != 0)
        {
            var data = documentStructuringConventions.Preview.Data;
            EpsPreview.Decode(documentStructuringConventions.Preview, postScript[data.Offset..data.End], output, cancellationToken);
        }
        else
        {
            EpsArtwork.Render(postScript, documentStructuringConventions.Bounds, size, output, cancellationToken);
        }

        return size;
    }

    /// <summary>Renders supported drawing commands into a transparent viewport without using an embedded preview.</summary>
    /// <param name="source">The encoded EPS image.</param>
    /// <param name="size">The pixel dimensions to which the PostScript bounding box is mapped.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel in packed top-down straight-alpha RGBA order.</param>
    /// <param name="cancellationToken">Cancels parsing and rendering.</param>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="NotSupportedException">The PostScript uses a drawing operation outside the managed subset.</exception>
    public static void Render(ReadOnlySpan<byte> source, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var output = GetOutput(destination, size);
        var container = EpsContainer.Read(source);
        var postScript = source[container.PostScript.Offset..container.PostScript.End];
        var documentStructuringConventions = EpsDocumentStructuringConventionsReader.Read(postScript, cancellationToken);
        EpsArtwork.Render(postScript, documentStructuringConventions.Bounds, size, output, cancellationToken);
    }

    /// <summary>Resolves the preferred raster dimensions without decoding its pixels.</summary>
    /// <param name="source">The encoded EPS image.</param>
    /// <param name="container">The binary section ranges.</param>
    /// <param name="documentStructuringConventions">The document metadata.</param>
    /// <param name="cancellationToken">Cancels discovery of the preview dimensions.</param>
    /// <returns>The preferred preview or artwork dimensions.</returns>
    private static ImageSize GetRasterSize(ReadOnlySpan<byte> source, EpsContainer container, in EpsDocumentStructuringConventions documentStructuringConventions, CancellationToken cancellationToken)
    {
        if (container.Tiff.Length != 0)
        {
            return TiffImages.GetSize(source[container.Tiff.Offset..container.Tiff.End], 0, cancellationToken);
        }

        var hasRasterBounds = documentStructuringConventions.Preview.Data.Length == 0 || container.Metafile.Length != 0;
        var size = hasRasterBounds ? documentStructuringConventions.Bounds.RasterSize : documentStructuringConventions.Preview.Size;
        _ = size.RedGreenBlueAlphaByteCount;
        return size;
    }

    /// <summary>Bounds pixel writes to exactly the requested viewport.</summary>
    /// <param name="destination">The caller's packed RGBA8 buffer.</param>
    /// <param name="size">The viewport dimensions.</param>
    /// <returns>The slice to write pixels into.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The buffer cannot hold the viewport.</exception>
    private static Span<byte> GetOutput(Span<byte> destination, ImageSize size)
    {
        var length = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        return destination[..length];
    }
}
