// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The packet grid described by SIZ and the effective coding markers.</summary>
/// <param name="Resolutions">The maximum number of resolution levels in the tile.</param>
/// <param name="Components">The number of image components.</param>
/// <param name="Layers">The number of quality layers.</param>
internal readonly record struct Jpeg2000ProgressionVolumesLimits(int Resolutions, int Components, int Layers);
