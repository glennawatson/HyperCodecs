// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The half-open packet ranges ordered by one progression.</summary>
/// <param name="FirstResolution">The first resolution included.</param>
/// <param name="EndResolution">The exclusive resolution end.</param>
/// <param name="FirstComponent">The first component included.</param>
/// <param name="EndComponent">The exclusive component end.</param>
/// <param name="EndLayer">The exclusive layer end, before removing previously decoded packets.</param>
/// <param name="Order">The order of packets within this volume.</param>
internal readonly record struct Jpeg2000ProgressionVolumesVolume(int FirstResolution, int EndResolution, int FirstComponent, int EndComponent, int EndLayer, Jpeg2000Progression Order);
