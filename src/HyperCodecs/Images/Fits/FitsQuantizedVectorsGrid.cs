// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The coordinates and reserved integer codes of a tile grid.</summary>
/// <param name="Scale">The sample spacing.</param>
/// <param name="Zero">The grid origin.</param>
/// <param name="Blank">The optional undefined-pixel marker.</param>
/// <param name="ZeroMarker">The optional exact-zero marker.</param>
internal readonly record struct FitsQuantizedVectorsGrid(double Scale, double Zero, int? Blank, int? ZeroMarker);
