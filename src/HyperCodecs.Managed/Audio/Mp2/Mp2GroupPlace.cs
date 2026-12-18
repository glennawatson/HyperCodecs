// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mp2;

/// <summary>Where a group of three layer 2 samples sits in the frame.</summary>
/// <param name="Subband">The subband.</param>
/// <param name="Part">The part of the frame, 0 to 2, which picks the scale factor.</param>
/// <param name="Step">The first time step of the group.</param>
internal readonly record struct Mp2GroupPlace(int Subband, int Part, int Step);
