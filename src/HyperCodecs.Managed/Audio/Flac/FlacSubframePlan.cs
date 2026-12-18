// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Flac;

/// <summary>The selected coding and upper bound for one FLAC subframe.</summary>
/// <param name="Order">A fixed predictor order, or a negative sentinel for constant or verbatim data.</param>
/// <param name="Wasted">The all-zero low bits removed from the samples.</param>
/// <param name="RiceParameter">The Rice parameter, or -1 for a raw residual.</param>
/// <param name="RawWidth">The number of bits in an escaped raw residual.</param>
/// <param name="Bits">An upper bound on the number of encoded bits.</param>
internal readonly record struct FlacSubframePlan(int Order, int Wasted, int RiceParameter, int RawWidth, int Bits);
