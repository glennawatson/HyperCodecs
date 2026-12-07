// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Describes the transform block whose residual is read.</summary>
/// <param name="Log2Size">The base 2 logarithm of the block side.</param>
/// <param name="ComponentIndex">The colour component: 0 luma, 1 Cb, 2 Cr.</param>
/// <param name="Intra">Whether the block belongs to an intra coding unit.</param>
/// <param name="Bypass">Whether the coding unit bypasses transform and quantisation.</param>
/// <param name="PredictionMode">The intra prediction mode of the block, when it is intra predicted.</param>
internal readonly record struct H265ResidualBlock(int Log2Size, int ComponentIndex, bool Intra, bool Bypass, int PredictionMode);
