// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Eps;

/// <summary>The raster-relevant document structuring conventions metadata of a PostScript section.</summary>
/// <param name="Bounds">The required bounding box.</param>
/// <param name="Preview">The optional ASCII raster preview.</param>
internal readonly record struct EpsDocumentStructuringConventions(EpsBounds Bounds, EpsPreview Preview);
