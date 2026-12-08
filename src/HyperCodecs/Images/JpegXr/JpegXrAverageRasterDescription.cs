// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXr;

/// <summary>The visible raster and the plane properties shared by its macroblocks.</summary>
/// <param name="Size">The visible dimensions before orientation.</param>
/// <param name="Orientation">The transform from stored coordinates to display coordinates.</param>
/// <param name="Window">The decoded grid and crop offsets.</param>
/// <param name="Plane">The primary plane's format and scaling.</param>
/// <param name="Quantizers">The current tile's average quantizers.</param>
internal readonly record struct JpegXrAverageRasterDescription(
    ImageSize Size,
    JpegXrOrientation Orientation,
    JpegXrWindow Window,
    JpegXrAveragePlane Plane,
    JpegXrCoefficients Quantizers);
