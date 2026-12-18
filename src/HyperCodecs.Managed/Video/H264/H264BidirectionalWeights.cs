// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The weights for the three colour planes of a block predicted from both lists.</summary>
/// <param name="Luma">The luma weights.</param>
/// <param name="Blue">The Cb weights.</param>
/// <param name="Red">The Cr weights.</param>
internal readonly record struct H264BidirectionalWeights(H264PlaneWeights Luma, H264PlaneWeights Blue, H264PlaneWeights Red);
