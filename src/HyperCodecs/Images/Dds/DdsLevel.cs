// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dds;

/// <summary>Locates one verified level inside a DDS payload.</summary>
/// <param name="Size">The mipmap dimensions.</param>
/// <param name="Offset">The byte offset from the start of the file.</param>
/// <param name="Pitch">The encoded bytes per row or block row.</param>
/// <param name="Length">The occupied bytes including row padding.</param>
internal readonly record struct DdsLevel(ImageSize Size, int Offset, int Pitch, int Length);
