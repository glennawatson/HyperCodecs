// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>The limits and options of applying an edge offset to a block.</summary>
/// <param name="Maximum">The largest sample value.</param>
/// <param name="Protected">Whether some samples may be exempt because they are lossless.</param>
/// <param name="Vector">Whether the samples inside the block can be filtered eight at a time.</param>
/// <param name="Wide">Whether runs of samples can be filtered with vectors wider than 128 bits.</param>
internal readonly record struct H265SampleAdaptiveOffsetLimits(int Maximum, bool Protected, bool Vector, bool Wide);
