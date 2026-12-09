// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The motion vectors of a block for the two reference lists.</summary>
/// <param name="First">The vector of list 0.</param>
/// <param name="Second">The vector of list 1.</param>
internal readonly record struct H264FullVectorPair(H264FullVector First, H264FullVector Second);
