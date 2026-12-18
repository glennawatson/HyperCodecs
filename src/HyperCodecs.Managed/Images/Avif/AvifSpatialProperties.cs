// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp4;

namespace HyperCodecs.Images.Avif;

/// <summary>The primary item's properties that can change its display dimensions.</summary>
/// <param name="SpatialExtents">The original item extent property.</param>
/// <param name="CleanAperture">The optional crop property.</param>
/// <param name="Rotate">The optional rotation property.</param>
/// <param name="HasDecodeConstraint">True for an unsupported transform or essential item property.</param>
internal readonly record struct AvifSpatialProperties(Mp4Box SpatialExtents, Mp4Box CleanAperture, Mp4Box Rotate, bool HasDecodeConstraint);
