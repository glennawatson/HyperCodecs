// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A vignette's values worked out once for an image.</summary>
/// <param name="CentreX">The centre's column.</param>
/// <param name="CentreY">The centre's row.</param>
/// <param name="InverseCorner">One over the distance from the centre to a corner.</param>
/// <param name="Inner">Where darkening starts, as a share of that distance.</param>
/// <param name="InverseRamp">One over the distance between where darkening starts and where it is full, or zero for a hard edge.</param>
/// <param name="Strength">The darkness at full strength, from 0 to 255.</param>
[DebuggerDisplay("VignetteShape CentreX {CentreX}, CentreY {CentreY}, InverseCorner {InverseCorner}, Inner {Inner}")]
internal readonly record struct VignetteShape(float CentreX, float CentreY, float InverseCorner, float Inner, float InverseRamp, float Strength);
