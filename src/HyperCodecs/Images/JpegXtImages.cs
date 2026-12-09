// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.JpegXt;

namespace HyperCodecs.Images;

/// <summary>Decodes JPEG XT base images, eight-bit base alpha, and Profile D high dynamic range without refinements.</summary>
public static class JpegXtImages
{
    /// <summary>Checks for JPEG XT or JPEG-HDR image extensions, excluding unrelated APP11 metadata.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="cancellationToken">Cancels extension parsing.</param>
    /// <returns>Whether recognized JPEG XT or JPEG-HDR image data is present.</returns>
    public static bool IsExtended(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return JpegHeader.Matches(source.Span) && JpegXtMarkers.Read(source, cancellationToken) is not null;
    }

    /// <summary>Decodes just the backward-compatible JPEG image into packed RGBA8, without applying extensions.</summary>
    /// <param name="source">The encoded JPEG or JPEG XT image.</param>
    /// <param name="destination">The caller's buffer, with four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels JPEG decoding.</param>
    /// <returns>The decoded image dimensions.</returns>
    /// <exception cref="InvalidDataException">The compatible JPEG image is invalid.</exception>
    public static ImageSize DecodeBase(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!JpegHeader.Matches(source.Span))
        {
            throw new InvalidDataException("Missing JPEG start-of-image marker.");
        }

        return JpegImage.Decode(source, destination, cancellationToken);
    }

    /// <summary>Decodes packed RGBA8, including eight-bit base alpha when present.</summary>
    /// <param name="source">The encoded JPEG or JPEG XT image.</param>
    /// <param name="destination">The caller's buffer, with four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels parsing and reconstruction.</param>
    /// <returns>The decoded image dimensions.</returns>
    /// <exception cref="NotSupportedException">The JPEG XT extensions require another output format or an unsupported profile.</exception>
    public static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var extensions = JpegXtMarkers.Read(source, cancellationToken);
        if (extensions is null)
        {
            return JpegImage.Decode(source, destination, cancellationToken);
        }

        ValidateExtensions(extensions);
        var header = JpegHeader.Read(source.Span, sizeOnly: false, cancellationToken);
        var specification = JpegXtColorSpecification.Read(extensions.GetSingle(JpegXtBoxType.ColorSpecification, cancellationToken).Span, header, cancellationToken);
        if (extensions.HasHighDynamicRangeProfileD || specification.HasHalfOutput || specification.BaseTableSelectors >= 0)
        {
            throw new NotSupportedException("The JPEG XT colour extension cannot be represented as ordinary RGBA8. Use DecodeHdr or explicitly request DecodeBase.");
        }

        var size = JpegImage.Decode(source, destination, cancellationToken);
        JpegXtAlpha.Apply(extensions, destination[..size.RedGreenBlueAlphaByteCount], size, cancellationToken);
        return size;
    }

    /// <summary>Decodes a supported JPEG XT high dynamic range image into top-down, straight RGBA half-float samples.</summary>
    /// <param name="source">The encoded JPEG XT Profile D image without refinement scans.</param>
    /// <param name="destination">The caller's buffer, with four half-float samples per pixel.</param>
    /// <param name="cancellationToken">Cancels parsing and reconstruction.</param>
    /// <returns>The decoded image dimensions.</returns>
    /// <exception cref="NotSupportedException">The image has no supported JPEG XT high dynamic range profile.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too small for the image.</exception>
    public static ImageSize DecodeHighDynamicRange(ReadOnlyMemory<byte> source, Span<Half> destination, CancellationToken cancellationToken)
    {
        var extensions = JpegXtMarkers.Read(source, cancellationToken);
        if (extensions is null || !extensions.HasHighDynamicRangeProfileD)
        {
            throw new NotSupportedException("Only JPEG XT Profile D HDR is supported.");
        }

        ValidateExtensions(extensions);
        var header = JpegHeader.Read(source.Span, sizeOnly: false, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, header.Size.RedGreenBlueAlphaByteCount, nameof(destination));

        JpegXtHighDynamicRange.Decode(source, destination, extensions, header, cancellationToken);
        return header.Size;
    }

    /// <summary>Rejects unsupported image extensions before starting reconstruction.</summary>
    /// <param name="extensions">The recognized extensions.</param>
    /// <exception cref="NotSupportedException">A profile, residual, or refinement is not supported.</exception>
    private static void ValidateExtensions(JpegXtExtensions extensions)
    {
        if (extensions.HasLegacyHighDynamicRange || extensions.HasUnsupportedProfile || extensions.Contains(JpegXtBoxType.Residual)
            || extensions.Contains(JpegXtBoxType.Refinement) || extensions.Contains(JpegXtBoxType.ResidualRefinement)
            || extensions.Contains(JpegXtBoxType.AlphaResidual) || extensions.Contains(JpegXtBoxType.AlphaRefinement)
            || extensions.Contains(JpegXtBoxType.AlphaResidualRefinement))
        {
            throw new NotSupportedException("The JPEG XT profile, residual, or refinement is not supported. DecodeBase is available for the compatible image.");
        }
    }
}
