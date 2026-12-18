// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>How a block is predicted: from list 0, from list 1, or from both.</summary>
/// <param name="List0">The motion for list 0.</param>
/// <param name="List1">The motion for list 1.</param>
internal readonly record struct H264BlockPrediction(H264ListMotion List0, H264ListMotion List1);
