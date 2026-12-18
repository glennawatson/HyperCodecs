// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Wmf;

/// <summary>The drawing state that can be saved and restored by WMF records.</summary>
/// <param name="Mapping">The logical-to-device mapping.</param>
/// <param name="Clip">The device-space clipping rectangle.</param>
/// <param name="Current">The current logical drawing position.</param>
/// <param name="Pen">The current stroke color, or transparent for a null pen.</param>
/// <param name="Brush">The current fill color, or transparent for a null brush.</param>
/// <param name="WindingFill">Whether nonzero winding determines a polygon's interior.</param>
internal readonly record struct WmfContext(WmfMapping Mapping, WmfBounds Clip, WmfPoint Current, uint Pen, uint Brush, bool WindingFill)
{
    /// <summary>The default solid black pen.</summary>
    private const uint Black = 0xFF00_0000;

    /// <summary>The default solid white brush.</summary>
    private const uint White = 0xFFFF_FFFF;

    /// <summary>Creates a transparent-surface context with a black pen and a white brush.</summary>
    /// <param name="frame">The logical frame and its natural raster size.</param>
    /// <param name="output">The requested raster size.</param>
    /// <returns>The initial rendering state.</returns>
    internal static WmfContext Start(WmfFrame frame, ImageSize output)
    {
        var mapping = new WmfMapping(frame.Origin, frame.Extent, default, new(frame.Size.Width, frame.Size.Height), frame.Size, output, Isotropic: false);
        return new(mapping, new(0, 0, output.Width, output.Height), default, Black, White, WindingFill: false);
    }
}
