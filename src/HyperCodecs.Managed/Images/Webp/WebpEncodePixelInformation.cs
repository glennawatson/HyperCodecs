// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Pixel information needed to select the VP8L transform and header flags.</summary>
/// <param name="First">The first RGBA word, with red in the lowest byte.</param>
/// <param name="Uniform">Whether every pixel matches the first word.</param>
/// <param name="HasAlpha">Whether at least one pixel has less than full opacity.</param>
internal readonly record struct WebpEncodePixelInformation(uint First, bool Uniform, bool HasAlpha);
