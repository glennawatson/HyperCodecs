// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>The coded image and the visible portion to write into a packed RGBA canvas.</summary>
/// <param name="Coded">The AVIF item dimensions that must agree with the AV1 sequence.</param>
/// <param name="Visible">The dimensions after clipping right and bottom padding.</param>
/// <param name="Stride">The distance between destination rows in pixels.</param>
internal readonly record struct Av1RasterTarget(ImageSize Coded, ImageSize Visible, int Stride);
