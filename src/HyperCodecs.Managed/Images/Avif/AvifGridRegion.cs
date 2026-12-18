// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>A visible tile rectangle in a packed RGBA canvas.</summary>
/// <param name="Offset">The byte offset of its first pixel.</param>
/// <param name="Size">The tile dimensions clipped to the canvas.</param>
internal readonly record struct AvifGridRegion(int Offset, ImageSize Size);
