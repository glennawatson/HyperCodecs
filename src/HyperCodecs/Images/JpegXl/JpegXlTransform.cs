// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>A reversible colour or palette transform on consecutive Modular channels.</summary>
/// <param name="Start">The first affected channel before this transform.</param>
/// <param name="Channels">The number of channels affected by a palette transform.</param>
/// <param name="Variant">The RCT variant, or the number of palette entries.</param>
/// <param name="Palette">Whether the transform adds a palette table.</param>
internal readonly record struct JpegXlTransform(int Start, int Channels, int Variant, bool Palette);
