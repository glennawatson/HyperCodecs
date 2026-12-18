// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Selects full-frame rows or one parity of a field in each picture.</summary>
/// <param name="LineShift">Zero for consecutive rows or one for alternating rows.</param>
/// <param name="SourceParity">The reference field parity, zero for frame motion.</param>
/// <param name="DestinationParity">The predicted field parity, zero for frame motion.</param>
/// <param name="Region">The part of the destination macroblock covered by the lattice.</param>
internal readonly record struct MpegVideoPredictionLattice(int LineShift, int SourceParity, int DestinationParity, MpegVideoFieldRegion Region);
