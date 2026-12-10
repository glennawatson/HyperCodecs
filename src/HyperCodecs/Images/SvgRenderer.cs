// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Xml;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Images;

/// <summary>Renders SVG shapes, paths and static paint without loading external resources.</summary>
public static class SvgRenderer
{
    /// <summary>Renders SVG or SVGZ into a packed, transparent RGBA8 viewport.</summary>
    /// <param name="source">The encoded SVG document.</param>
    /// <param name="size">The output viewport dimensions.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels document processing and rasterization.</param>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer does not fit the image.</exception>
    /// <exception cref="InvalidDataException">The SVG document or viewport is invalid.</exception>
    public static void Render(ReadOnlyMemory<byte> source, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var length = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));

        var pixels = destination[..length];
        if (SvgEmbeddedImage.TryRenderStandalone(source.Span, size, pixels, cancellationToken))
        {
            return;
        }

        try
        {
            using var reads = new SvgRenderReads();
            using var document = SvgMarkup.Open(source, reads, cancellationToken);
            SvgScene.Render(source, document, size, pixels, cancellationToken);
            document.Drain();
        }
        catch (XmlException exception)
        {
            throw new InvalidDataException("Invalid SVG XML.", exception);
        }
    }
}
