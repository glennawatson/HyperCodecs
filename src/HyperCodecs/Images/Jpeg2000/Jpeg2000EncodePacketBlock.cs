// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>One block's contribution to a packet.</summary>
/// <param name="NominalPlanes">The quantizer's available magnitude depth, or zero for an empty subband rectangle.</param>
/// <param name="Planes">The number of significant magnitude planes.</param>
/// <param name="Length">The number of MQ bytes, excluding the dummy byte.</param>
internal readonly record struct Jpeg2000EncodePacketBlock(int NominalPlanes, int Planes, int Length);
