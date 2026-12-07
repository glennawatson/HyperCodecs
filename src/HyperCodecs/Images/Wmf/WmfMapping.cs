// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Wmf;

/// <summary>Maps logical coordinates through the viewport to packed image pixels.</summary>
/// <param name="WindowOrigin">The logical origin.</param>
/// <param name="WindowExtent">The signed logical extents.</param>
/// <param name="ViewportOrigin">The device origin.</param>
/// <param name="ViewportExtent">The signed device extents.</param>
/// <param name="Device">The natural size of the device window.</param>
/// <param name="Output">The requested raster size.</param>
/// <param name="Isotropic">Whether the logical axes use equal scale in the device window.</param>
internal readonly record struct WmfMapping(
    WmfPoint WindowOrigin,
    WmfPoint WindowExtent,
    WmfPoint ViewportOrigin,
    WmfPoint ViewportExtent,
    ImageSize Device,
    ImageSize Output,
    bool Isotropic)
{
    /// <summary>Leaves headroom for arithmetic on off-screen coordinates.</summary>
    private const int CoordinateLimit = int.MaxValue / ImageSize.PixelBytes;

    /// <summary>Moves an origin without wrapping signed coordinates.</summary>
    /// <param name="origin">The current origin.</param>
    /// <param name="offset">The relative offset.</param>
    /// <returns>The new origin.</returns>
    internal static WmfPoint Offset(WmfPoint origin, WmfPoint offset) => new(AddCoordinate(origin.X, offset.X), AddCoordinate(origin.Y, offset.Y));

    /// <summary>Maps a logical point to rounded raster coordinates.</summary>
    /// <param name="point">The logical point.</param>
    /// <returns>The raster point, saturated well outside a representable viewport.</returns>
    internal WmfPoint Map(WmfPoint point)
    {
        var scaleX = (double)ViewportExtent.X / WindowExtent.X;
        var scaleY = (double)ViewportExtent.Y / WindowExtent.Y;
        if (Isotropic)
        {
            var scale = Math.Min(Math.Abs(scaleX), Math.Abs(scaleY));
            scaleX = Math.CopySign(scale, scaleX);
            scaleY = Math.CopySign(scale, scaleY);
        }

        return new(
            MapAxis(point.X, WindowOrigin.X, ViewportOrigin.X, scaleX, (double)Output.Width / Device.Width),
            MapAxis(point.Y, WindowOrigin.Y, ViewportOrigin.Y, scaleY, (double)Output.Height / Device.Height));
    }

    /// <summary>Maps a logical rectangle and orders the resulting edges after reflections.</summary>
    /// <param name="bounds">The logical rectangle.</param>
    /// <returns>The device rectangle.</returns>
    internal WmfBounds Map(WmfBounds bounds)
    {
        if (bounds.IsEmpty)
        {
            return default;
        }

        WmfPoint startPoint = new(bounds.Left, bounds.Top);
        WmfPoint endPoint = new(bounds.Right, bounds.Bottom);
        var start = Map(startPoint);
        var end = Map(endPoint);
        return new(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
    }

    /// <summary>Adds a relative offset and rejects origins that exceed signed coordinates.</summary>
    /// <param name="origin">The current coordinate.</param>
    /// <param name="offset">The relative offset.</param>
    /// <returns>The new coordinate.</returns>
    /// <exception cref="InvalidDataException">The computed coordinate exceeds signed 32-bit range.</exception>
    private static int AddCoordinate(int origin, int offset)
    {
        var sum = (long)origin + offset;
        if (sum is < int.MinValue or > int.MaxValue)
        {
            throw new InvalidDataException("A WMF origin exceeds the supported coordinate range.");
        }

        return (int)sum;
    }

    /// <summary>Maps one coordinate while leaving room for stroke arithmetic.</summary>
    /// <param name="value">The logical coordinate.</param>
    /// <param name="windowOrigin">The logical origin on this axis.</param>
    /// <param name="viewportOrigin">The device origin on this axis.</param>
    /// <param name="scale">The logical-to-device scale.</param>
    /// <param name="outputScale">The device-to-raster scale.</param>
    /// <returns>The rounded raster coordinate.</returns>
    private static int MapAxis(int value, int windowOrigin, int viewportOrigin, double scale, double outputScale)
    {
        var pixel = ((((double)value - windowOrigin) * scale) + viewportOrigin) * outputScale;
        return (int)Math.Clamp(Math.Round(pixel, MidpointRounding.AwayFromZero), -CoordinateLimit, CoordinateLimit);
    }
}
