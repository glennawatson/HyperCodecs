// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.EmfPlus;

/// <summary>A bitmap or clamp attribute object referring to validated bytes in the metafile.</summary>
/// <param name="Offset">The absolute offset of the first BGRA pixel.</param>
/// <param name="Size">The bitmap dimensions, or zero for a non-bitmap slot.</param>
/// <param name="IsAttributes">Whether the slot contains bitmap-clamp image attributes.</param>
internal readonly record struct EmfPlusRasterObject(int Offset, ImageSize Size, bool IsAttributes);
