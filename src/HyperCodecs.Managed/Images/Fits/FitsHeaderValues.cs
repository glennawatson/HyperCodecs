// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>Optional calibration and random grouping cards in a FITS header.</summary>
/// <param name="Scaling">The raw-to-physical conversion.</param>
/// <param name="RandomGroups">Whether this is an obsolete random-groups primary.</param>
/// <param name="ParameterCount">The count of parameters or supplemental data elements.</param>
/// <param name="GroupCount">The number of groups.</param>
/// <param name="TiledImage">Whether a binary table declares ZIMAGE.</param>
internal readonly record struct FitsHeaderValues(FitsScaling Scaling, bool RandomGroups, long ParameterCount, long GroupCount, bool TiledImage);
