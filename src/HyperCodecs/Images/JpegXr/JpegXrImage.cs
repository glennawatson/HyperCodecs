// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Images.JpegXr;

/// <summary>Dispatches JPEG XR files and raw codestreams through the same managed decoder.</summary>
internal static class JpegXrImage
{
    /// <summary>The Annex A identifier of an unsigned 8-bit grayscale image.</summary>
    private static readonly Guid Gray8 = new("6fddc324-4e03-4bfe-b185-3d77768dc908");

    /// <summary>The Annex A identifier of tightly packed red-first color samples.</summary>
    private static readonly Guid RedGreenBlue24 = new("6fddc324-4e03-4bfe-b185-3d77768dc90d");

    /// <summary>The Annex A identifier of tightly packed blue-first color samples.</summary>
    private static readonly Guid BlueGreenRed24 = new("6fddc324-4e03-4bfe-b185-3d77768dc90c");

    /// <summary>The Annex A identifier of blue-first color samples with a padding byte.</summary>
    private static readonly Guid BlueGreenRed32 = new("6fddc324-4e03-4bfe-b185-3d77768dc90e");

    /// <summary>Checks both signatures defined by T.832.</summary>
    /// <param name="source">The encoded image bytes.</param>
    /// <returns>Whether the data begins with a file or raw codestream signature.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) => JpegXrContainer.Matches(source) || JpegXrHeader.Matches(source);

    /// <summary>Reads the display dimensions without limiting the codestream to the supported pixel modes.</summary>
    /// <param name="source">The complete wrapped image or raw codestream.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The display size after orientation.</returns>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var location = ReadLocation(source, cancellationToken);
        var reader = JpegXrHeader.Open(source.Slice(location.ImageOffset, location.ImageLength));
        var header = JpegXrHeader.Read(ref reader);
        var orientation = ResolveOrientation(location, header);
        return JpegXrAveragePixels.Orient(header.Size, orientation);
    }

    /// <summary>Decodes the first opaque 8-bit DC-only image into packed top-down RGBA.</summary>
    /// <param name="source">The complete wrapped image or raw codestream.</param>
    /// <param name="destination">The output span, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels header parsing or macroblock decoding.</param>
    /// <returns>The display size after orientation.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination cannot hold the complete image.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var location = ReadLocation(source, cancellationToken);
        var reader = JpegXrHeader.Open(source.Slice(location.ImageOffset, location.ImageLength));
        var header = JpegXrHeader.Read(ref reader);
        var orientation = ResolveOrientation(location, header);
        JpegXrHeader.CheckDecodeFeatures(header);
        CheckPixelFormat(location, header);
        var window = JpegXrHeader.ReadWindow(ref reader, header);
        var plane = JpegXrAveragePlane.Read(ref reader, header.Colour);
        var quantizers = JpegXrAveragePacket.Open(ref reader, header, plane);

        var size = JpegXrAveragePixels.Orient(header.Size, orientation);
        var byteCount = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, byteCount, nameof(destination));

        var raster = new JpegXrAverageRasterDescription(header.Size, orientation, window, plane, quantizers);
        JpegXrAverageRaster.Decode(ref reader, MemoryMarshal.Cast<byte, uint>(destination[..byteCount]), raster, cancellationToken);
        return size;
    }

    /// <summary>Locates the bounded codestream regardless of whether it is wrapped.</summary>
    /// <param name="source">The full encoded source.</param>
    /// <param name="cancellationToken">Cancels directory parsing.</param>
    /// <returns>The byte range and any overrides from the directory.</returns>
    private static JpegXrLocation ReadLocation(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return JpegXrContainer.Matches(source)
            ? JpegXrContainer.Read(source, cancellationToken)
            : new JpegXrLocation(default, JpegXrOrientation.Identity, 0, source.Length, 0, default);
    }

    /// <summary>Chooses the display transform from the directory when the codestream is wrapped.</summary>
    /// <param name="location">The stream location and directory fields, if any.</param>
    /// <param name="header">The codestream's own dimensions and display transform.</param>
    /// <returns>The effective display transform.</returns>
    /// <exception cref="InvalidDataException">The wrapped and stored dimensions disagree.</exception>
    private static JpegXrOrientation ResolveOrientation(JpegXrLocation location, JpegXrImageHeader header)
    {
        if (location.ImageOffset == 0)
        {
            return header.Orientation;
        }

        if (location.Size != header.Size)
        {
            throw new InvalidDataException("The JPEG XR directory and codestream declare different dimensions.");
        }

        // Annex A gives the directory orientation priority over the codestream's orientation.
        return location.Orientation;
    }

    /// <summary>Rejects wrapped layouts incompatible with opaque 8-bit output.</summary>
    /// <param name="location">The directory's layout and separate alpha length.</param>
    /// <param name="header">The codestream output color format.</param>
    /// <exception cref="NotSupportedException">The directory requests alpha or an unsupported layout.</exception>
    private static void CheckPixelFormat(JpegXrLocation location, JpegXrImageHeader header)
    {
        if (location.ImageOffset == 0)
        {
            return;
        }

        var format = location.PixelFormat;
        var supportedColor = header.Colour == 0
            ? format == Gray8
            : format == RedGreenBlue24 || format == BlueGreenRed24 || format == BlueGreenRed32;
        if (location.AlphaLength != 0 || !supportedColor)
        {
            throw new NotSupportedException("The JPEG XR container pixel format is not opaque 8-bit grayscale or RGB.");
        }
    }
}
