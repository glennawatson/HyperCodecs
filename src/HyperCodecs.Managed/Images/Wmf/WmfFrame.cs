// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Wmf;

/// <summary>The logical frame and its natural raster size.</summary>
/// <param name="Origin">The logical origin.</param>
/// <param name="Extent">The signed horizontal and vertical extents.</param>
/// <param name="Size">The natural dimensions in pixels.</param>
internal readonly record struct WmfFrame(WmfPoint Origin, WmfPoint Extent, ImageSize Size)
{
    /// <summary>The reference playback resolution used for physical frames.</summary>
    internal const ushort PixelsPerInch = 96;

    /// <summary>The denominator used to compute a half-unit rounding bias.</summary>
    private const int RoundDivisor = 2;

    /// <summary>Uses the physical frame when present, or resolves a standard metafile's initial viewport.</summary>
    /// <param name="data">The metafile bytes.</param>
    /// <param name="header">The validated header.</param>
    /// <param name="cancellationToken">Cancels record parsing.</param>
    /// <returns>The initial playback frame.</returns>
    internal static WmfFrame Read(ReadOnlySpan<byte> data, in WmfHeader header, CancellationToken cancellationToken)
    {
        if (header.UnitsPerInch != 0)
        {
            var bounds = header.Frame;
            var units = header.UnitsPerInch;
            var size = new ImageSize(ToPixels(bounds.Width, units), ToPixels(bounds.Height, units));
            return new(new(bounds.Left, bounds.Top), new(bounds.Width, bounds.Height), size);
        }

        return ReadStandard(data, in header, cancellationToken);
    }

    /// <summary>Reads the initial logical window or infers it from drawing operands.</summary>
    /// <param name="data">The metafile bytes.</param>
    /// <param name="header">The validated standard header.</param>
    /// <param name="cancellationToken">Cancels the record scan.</param>
    /// <returns>The initial logical frame and its raster size.</returns>
    private static WmfFrame ReadStandard(ReadOnlySpan<byte> data, in WmfHeader header, CancellationToken cancellationToken)
    {
        var records = new WmfRecords(data, in header);
        var origin = default(WmfPoint);
        var extent = default(WmfPoint);
        while (records.Read(out var type, out var parameters, cancellationToken))
        {
            if (type == WmfRecordType.SetWindowOrigin)
            {
                origin = WmfParameters.ReadReversedPoint(parameters);
            }
            else if (type == WmfRecordType.SetWindowExtent)
            {
                extent = WmfParameters.ReadReversedPoint(parameters);
            }
            else if (Draws(type))
            {
                break;
            }
        }

        return extent.X != 0 && extent.Y != 0
            ? new(origin, extent, new(Math.Abs(extent.X), Math.Abs(extent.Y)))
            : InferBounds(data, in header, cancellationToken);
    }

    /// <summary>Identifies the first supported operation that paints into the frame.</summary>
    /// <param name="type">The record type.</param>
    /// <returns>Whether the record paints pixels.</returns>
    private static bool Draws(WmfRecordType type) => type is WmfRecordType.LineTo or WmfRecordType.Rectangle or WmfRecordType.Ellipse or
        WmfRecordType.Polygon or WmfRecordType.Polyline or WmfRecordType.SetPixel or WmfRecordType.StretchDeviceIndependentBitmap;

    /// <summary>Derives a frame from supported drawing coordinates when no window was declared.</summary>
    /// <param name="data">The complete standard WMF.</param>
    /// <param name="header">The validated header.</param>
    /// <param name="cancellationToken">Cancels the record scan.</param>
    /// <returns>The bounds of the supported artwork.</returns>
    /// <exception cref="NotSupportedException">The file has no supported geometry from which to derive a frame.</exception>
    private static WmfFrame InferBounds(ReadOnlySpan<byte> data, in WmfHeader header, CancellationToken cancellationToken)
    {
        var records = new WmfRecords(data, in header);
        var bounds = new WmfBounds(int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        var current = default(WmfPoint);
        while (records.Read(out var type, out var parameters, cancellationToken))
        {
            bounds = IncludeRecord(bounds, ref current, type, parameters, cancellationToken);
        }

        if (bounds.IsEmpty)
        {
            throw new NotSupportedException("The standard WMF has no window extents or supported geometry from which to infer a frame.");
        }

        return new(new(bounds.Left, bounds.Top), new(bounds.Width, bounds.Height), new(bounds.Width, bounds.Height));
    }

    /// <summary>Adds the logical coordinates of a drawing record to the inferred frame.</summary>
    /// <param name="bounds">The accumulated bounds.</param>
    /// <param name="current">The current logical pen position.</param>
    /// <param name="type">The record type.</param>
    /// <param name="parameters">The record payload.</param>
    /// <param name="cancellationToken">Cancels the point scan.</param>
    /// <returns>The enlarged frame.</returns>
    private static WmfBounds IncludeRecord(WmfBounds bounds, ref WmfPoint current, WmfRecordType type, ReadOnlySpan<byte> parameters, CancellationToken cancellationToken)
    {
        switch (type)
        {
            case WmfRecordType.MoveTo:
            {
                current = WmfParameters.ReadReversedPoint(parameters);
                return bounds;
            }

            case WmfRecordType.LineTo:
            {
                bounds = bounds.Include(current);
                current = WmfParameters.ReadReversedPoint(parameters);
                return bounds.Include(current);
            }

            case WmfRecordType.Rectangle or WmfRecordType.Ellipse:
            {
                return IncludeShape(bounds, WmfParameters.ReadRectangle(parameters));
            }

            case WmfRecordType.StretchDeviceIndependentBitmap:
            {
                return IncludeShape(bounds, WmfStretchDeviceIndependentBitmap.ReadDestination(parameters));
            }

            case WmfRecordType.SetPixel:
            {
                return bounds.Include(WmfParameters.ReadPixelPoint(parameters));
            }

            case WmfRecordType.Polygon or WmfRecordType.Polyline:
            {
                return IncludePoints(bounds, WmfParameters.ReadPointArray(parameters), cancellationToken);
            }

            default:
            {
                return bounds;
            }
        }
    }

    /// <summary>Adds both inclusive corners of a nonempty destination rectangle.</summary>
    /// <param name="bounds">The accumulated bounds.</param>
    /// <param name="shape">The half-open destination rectangle.</param>
    /// <returns>The enlarged frame.</returns>
    private static WmfBounds IncludeShape(WmfBounds bounds, WmfBounds shape) =>
        shape.IsEmpty ? bounds : bounds.Include(new(shape.Left, shape.Top)).Include(new(shape.Right - 1, shape.Bottom - 1));

    /// <summary>Includes the vertices of a polyline or polygon.</summary>
    /// <param name="bounds">The accumulated bounds.</param>
    /// <param name="points">The validated point array.</param>
    /// <param name="cancellationToken">Cancels the point scan.</param>
    /// <returns>The enlarged frame.</returns>
    private static WmfBounds IncludePoints(WmfBounds bounds, ReadOnlySpan<byte> points, CancellationToken cancellationToken)
    {
        for (var offset = 0; offset < points.Length; offset += WmfParameters.PointBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bounds = bounds.Include(WmfParameters.ReadPoint(points[offset..]));
        }

        return bounds;
    }

    /// <summary>Rounds a physical extent to the nearest reference-resolution pixel.</summary>
    /// <param name="extent">The logical extent.</param>
    /// <param name="units">The number of logical units per inch.</param>
    /// <returns>At least one pixel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ToPixels(int extent, int units) => Math.Max(1, ((extent * PixelsPerInch) + (units / RoundDivisor)) / units);
}
