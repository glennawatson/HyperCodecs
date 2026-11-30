// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperCodecs.Mp4;

/// <summary>The boxes of a sample table that give a track's sample sizes, places and times.</summary>
/// <param name="Sizes">The sample size box.</param>
/// <param name="Runs">The sample to chunk box.</param>
/// <param name="Offsets">The chunk offset box.</param>
/// <param name="IsWide">Whether the chunk offsets are 64 bits.</param>
/// <param name="Times">The time to sample box.</param>
internal readonly record struct Mp4TableBoxes(Mp4Box Sizes, Mp4Box Runs, Mp4Box Offsets, bool IsWide, Mp4Box Times);
