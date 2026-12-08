// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXr;

/// <summary>A decoded block's origin relative to the unrotated visible image.</summary>
/// <param name="Size">The visible raster's unrotated dimensions.</param>
/// <param name="Orientation">The output transform.</param>
/// <param name="X">The left edge relative to the visible area.</param>
/// <param name="Y">The top edge relative to the visible area.</param>
internal readonly record struct JpegXrAveragePixelsMacroblock(ImageSize Size, JpegXrOrientation Orientation, int X, int Y);
