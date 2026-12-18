// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Where the co-located partition of a direct predicted block lies in the co-located picture.</summary>
/// <param name="Address">The address of the co-located macroblock.</param>
/// <param name="Row">The row inside the co-located macroblock.</param>
/// <param name="Scale">How the vertical motion component relates to the current macroblock.</param>
internal readonly record struct H264FullColocatedPlace(int Address, int Row, int Scale);
