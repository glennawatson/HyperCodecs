// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The canvas, first frame rectangle, and compressed image chunk of a WebP file.</summary>
/// <param name="Canvas">The dimensions of the output surface.</param>
/// <param name="Size">The dimensions of the first frame.</param>
/// <param name="Image">The compressed frame chunk.</param>
/// <param name="X">The horizontal frame offset.</param>
/// <param name="Y">The vertical frame offset.</param>
/// <param name="Blend">Whether to blend the first frame into the initially transparent canvas.</param>
/// <param name="Alpha">The optional separate alpha chunk.</param>
internal readonly record struct WebpFrameLayout(ImageSize Canvas, ImageSize Size, WebpChunk Image, int X, int Y, bool Blend, WebpChunk Alpha);
