// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Text;
using System.Numerics;
using System.Xml;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Images.Svg;

/// <summary>Draws self-contained PNG and JPEG resources in the placement rectangle of SVG 2 section 12.3.</summary>
internal static class SvgEmbeddedImage
{
    /// <summary>The supported inline PNG media type and encoding.</summary>
    private const string PngPrefix = "data:image/png;base64,";

    /// <summary>The supported inline JPEG media type and encoding.</summary>
    private const string JpegPrefix = "data:image/jpeg;base64,";

    /// <summary>The blue channel's offset in an RGBA pixel.</summary>
    private const int BlueChannel = 2;

    /// <summary>The largest encoded resource rented by the standalone render path.</summary>
    private const int MaximumEncodedBytes = 0x10000000;

    /// <summary>Decodes and draws an inline referenced image, without opening external resources.</summary>
    /// <param name="element">The image element and its placement attributes.</param>
    /// <param name="frame">The enclosing transform, viewport and presentation.</param>
    /// <param name="surface">The destination raster and cancellation token.</param>
    /// <param name="context">The document memory budget and local references.</param>
    /// <exception cref="InvalidDataException">The data URL or its raster data is invalid.</exception>
    internal static void Draw(XmlReader element, in SvgFrame frame, SvgSurface surface, ref SvgSceneContext context)
    {
        var reference = SvgScene.Reference(element);
        var prefix = PrefixLength(reference);
        if (!frame.Style.Visible || prefix == 0)
        {
            return;
        }

        var payload = reference[prefix..];
        var capacity = Base64.GetMaxDecodedFromUtf8Length(payload.Length);
        context.ReserveLayer(capacity);
        var pool = ArrayPool<byte>.Shared;
        var encoded = pool.Rent(capacity);
        try
        {
            if (!Convert.TryFromBase64Chars(payload, encoded.AsSpan(0, capacity), out var length) || !Matches(encoded.AsSpan(0, length), prefix))
            {
                throw new InvalidDataException("Invalid SVG inline image.");
            }

            DrawRaster(element, frame, surface, ref context, encoded.AsMemory(0, length));
        }
        finally
        {
            pool.Return(encoded);
            context.ReleaseLayer(capacity);
        }
    }

    /// <summary>Renders the writer's exact PNG envelope directly into a matching viewport.</summary>
    /// <param name="source">The complete SVG source.</param>
    /// <param name="size">The render viewport dimensions.</param>
    /// <param name="destination">The packed output pixels.</param>
    /// <param name="cancellationToken">Cancels PNG parsing and decoding.</param>
    /// <returns>False when the document needs normal SVG parsing and placement.</returns>
    internal static bool TryRenderStandalone(ReadOnlySpan<byte> source, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        var payload = SvgRasterEnvelope.Payload(source, size);
        var capacity = Base64.GetMaxDecodedFromUtf8Length(payload.Length);
        if (capacity is 0 or > MaximumEncodedBytes)
        {
            return false;
        }

        var pool = ArrayPool<byte>.Shared;
        var rented = pool.Rent(capacity);
        try
        {
            if (Base64.DecodeFromUtf8(payload, rented.AsSpan(0, capacity), out _, out var length) != OperationStatus.Done)
            {
                return false;
            }

            var encoded = rented.AsMemory(0, length);
            if (!PngImage.Matches(encoded.Span))
            {
                return false;
            }

            var position = PngImage.SignatureLength;
            var header = PngImage.ReadHeader(encoded.Span, ref position, cancellationToken);
            if (header.Size != size)
            {
                return false;
            }

            _ = PngImage.Decode(encoded, destination, header, position, cancellationToken);
            SvgImageBlit.ClearTransparent(destination, size, cancellationToken);
            return true;
        }
        finally
        {
            pool.Return(rented);
        }
    }

    /// <summary>Finds the start of a supported inline image payload.</summary>
    /// <param name="reference">The reference URI.</param>
    /// <returns>The prefix length, or zero for unsupported references.</returns>
    private static int PrefixLength(ReadOnlySpan<char> reference)
    {
        if (reference.StartsWith(PngPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return PngPrefix.Length;
        }

        return reference.StartsWith(JpegPrefix, StringComparison.OrdinalIgnoreCase) ? JpegPrefix.Length : 0;
    }

    /// <summary>Requires the raster signature to match its declared media type.</summary>
    /// <param name="bytes">The decoded data URL payload.</param>
    /// <param name="prefix">The length of the matched media type prefix.</param>
    /// <returns>Whether the signature is appropriate for the referenced format.</returns>
    private static bool Matches(ReadOnlySpan<byte> bytes, int prefix) => prefix == PngPrefix.Length ? PngImage.Matches(bytes) : JpegHeader.Matches(bytes);

    /// <summary>Applies image placement and clips before resampling the decoded pixels.</summary>
    /// <param name="element">The image element.</param>
    /// <param name="frame">The inherited geometry.</param>
    /// <param name="surface">The output surface.</param>
    /// <param name="context">The document state.</param>
    /// <param name="encoded">The referenced raster file.</param>
    private static void DrawRaster(XmlReader element, in SvgFrame frame, SvgSurface surface, ref SvgSceneContext context, ReadOnlyMemory<byte> encoded)
    {
        var token = surface.CancellationToken;
        var size = ImageDecoders.GetSize(encoded.Span, token);
        var rectangle = Placement(element, frame.Viewport, size);
        var source = new SvgViewBox(0, 0, size.Width, size.Height);
        if (surface.Size == size && CanBlit(element, frame, rectangle, source))
        {
            // A default placement means no resampling or clipping is needed.
            DecodeAndPaint(encoded, size, default, surface, ref context);
            return;
        }

        if (rectangle.Width <= 0 || rectangle.Height <= 0 || !Matrix3x2.Invert(frame.Transform, out var viewportInverse))
        {
            return;
        }

        var transform = source.Map(rectangle, element.GetAttribute("preserveAspectRatio")) * frame.Transform;
        if (!Matrix3x2.Invert(transform, out var inverse))
        {
            return;
        }

        var outline = new SvgShape(null, rectangle);
        var bounds = SvgRaster.Bounds(outline, frame.Transform, 0, surface.Size, token);
        if (bounds.Left >= bounds.Right || bounds.Top >= bounds.Bottom)
        {
            return;
        }

        var clipped = SvgClipPaths.Apply(element, frame, outline, ref context, token);
        var clip = new SvgClip(rectangle, viewportInverse, null, clipped.Clip);
        DecodeAndPaint(encoded, size, new(inverse, source, bounds, clip), surface, ref context);
    }

    /// <summary>Checks whether every source pixel maps directly to a destination pixel without a clip.</summary>
    /// <param name="element">The image element.</param>
    /// <param name="frame">Its inherited transform and clip.</param>
    /// <param name="rectangle">The placement rectangle.</param>
    /// <param name="source">The intrinsic image rectangle.</param>
    /// <returns>Whether the image can be painted without sampling coverage.</returns>
    private static bool CanBlit(XmlReader element, in SvgFrame frame, SvgViewBox rectangle, SvgViewBox source) =>
        rectangle == source && frame.Transform.IsIdentity && frame.Clip is null && SvgGeometry.Presentation(element, "clip-path").IsEmpty;

    /// <summary>Resolves position and dimensions, using the intrinsic aspect ratio for auto sizes.</summary>
    /// <param name="element">The image providing its geometry.</param>
    /// <param name="viewport">The percentage-length reference rectangle.</param>
    /// <param name="size">The intrinsic image dimensions.</param>
    /// <returns>The image's viewport in local coordinates.</returns>
    private static SvgViewBox Placement(XmlReader element, SvgViewBox viewport, ImageSize size)
    {
        var x = SvgGeometry.Length(element, "x", viewport.Width, 0);
        var y = SvgGeometry.Length(element, "y", viewport.Height, 0);
        var width = SvgGeometry.Length(element, "width", viewport.Width, float.NaN);
        var height = SvgGeometry.Length(element, "height", viewport.Height, float.NaN);
        if (float.IsNaN(width))
        {
            width = float.IsNaN(height) ? size.Width : height * size.Width / size.Height;
        }

        return new(x, y, width, float.IsNaN(height) ? width * size.Height / size.Width : height);
    }

    /// <summary>Rents the decoded pixels only while the image is being drawn.</summary>
    /// <param name="encoded">The image file.</param>
    /// <param name="size">The intrinsic dimensions.</param>
    /// <param name="placement">The destination bounding and coordinate state.</param>
    /// <param name="surface">The destination.</param>
    /// <param name="context">The document's raster memory budget.</param>
    private static void DecodeAndPaint(ReadOnlyMemory<byte> encoded, ImageSize size, in RasterPlacement placement, SvgSurface surface, ref SvgSceneContext context)
    {
        var length = size.RedGreenBlueAlphaByteCount;
        context.ReserveLayer(length);
        var pool = ArrayPool<byte>.Shared;
        var raster = pool.Rent(length);
        try
        {
            var pixels = raster.AsSpan(0, length);
            _ = ImageDecoders.Decode(encoded, pixels, surface.CancellationToken);
            if (placement.Clip is null)
            {
                SvgImageBlit.Composite(pixels, surface);
            }
            else
            {
                Paint(pixels, size, placement, surface);
            }
        }
        finally
        {
            pool.Return(raster);
            context.ReleaseLayer(length);
        }
    }

    /// <summary>Composites nearest-source samples, with SIMD coverage at the image and viewport edges.</summary>
    /// <param name="source">Packed straight-alpha pixels.</param>
    /// <param name="size">The source dimensions.</param>
    /// <param name="placement">The destination bounding and coordinate state.</param>
    /// <param name="surface">The destination.</param>
    private static void Paint(ReadOnlySpan<byte> source, ImageSize size, in RasterPlacement placement, SvgSurface surface)
    {
        var bounds = placement.Bounds;
        for (var y = bounds.Top; y < bounds.Bottom; y++)
        {
            surface.CancellationToken.ThrowIfCancellationRequested();
            for (var x = bounds.Left; x < bounds.Right; x++)
            {
                var samples = SvgSamples.Pixel(x, y);
                var mask = SvgClipCoverage.Intersect(placement.Clip, samples) & samples.Transform(placement.Inverse).Inside(placement.Source);
                if (mask == 0)
                {
                    continue;
                }

                const float Half = 0.5F;
                var center = Vector2.Transform(new(x + Half, y + Half), placement.Inverse);
                var column = Math.Clamp((int)center.X, 0, size.Width - 1);
                var row = Math.Clamp((int)center.Y, 0, size.Height - 1);
                var pixel = source.Slice(((row * size.Width) + column) * ImageSize.PixelBytes, ImageSize.PixelBytes);
                var target = surface.Pixels.Slice(((y * surface.Size.Width) + x) * ImageSize.PixelBytes, ImageSize.PixelBytes);
                SvgRaster.Over(target, new(pixel[0], pixel[1], pixel[BlueChannel], pixel[^1]), 1, mask);
            }
        }
    }

    /// <summary>The image's prepared coordinate mappings and scan extent.</summary>
    /// <param name="Inverse">The map from device pixels to source samples.</param>
    /// <param name="Source">The valid source sample bounds.</param>
    /// <param name="Bounds">The output pixels to consider.</param>
    /// <param name="Clip">The clip stack, or null for a pixel-aligned full-surface copy.</param>
    private readonly record struct RasterPlacement(Matrix3x2 Inverse, SvgViewBox Source, SvgRasterSvgBounds Bounds, SvgClip? Clip);
}
