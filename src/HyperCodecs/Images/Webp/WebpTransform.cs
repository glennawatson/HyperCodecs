// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>A transform and its decoded auxiliary image.</summary>
/// <param name="Kind">The transform operation.</param>
/// <param name="Width">The image width before the transform.</param>
/// <param name="Bits">The block scaling or packing exponent.</param>
/// <param name="Data">The rented auxiliary pixels, or null when not needed.</param>
/// <param name="Count">The number of initialized auxiliary pixels.</param>
internal readonly record struct WebpTransform(WebpTransformKind Kind, int Width, int Bits, uint[]? Data, int Count);
