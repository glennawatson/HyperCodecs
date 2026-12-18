// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Gif;

/// <summary>The Graphic Control Extension fields used for raster composition and timing.</summary>
/// <param name="TransparentIndex">The unchanged-pixel index, or -1 if transparency is disabled.</param>
/// <param name="DelayCentiseconds">The encoded delay in hundredths of a second.</param>
/// <param name="Disposal">The operation applied to the canvas after display.</param>
internal readonly record struct GifControl(int TransparentIndex, ushort DelayCentiseconds, GifDisposal Disposal)
{
    /// <summary>Gets the defaults for an image with no Graphic Control Extension.</summary>
    internal static GifControl None => new(-1, 0, GifDisposal.Unspecified);
}
