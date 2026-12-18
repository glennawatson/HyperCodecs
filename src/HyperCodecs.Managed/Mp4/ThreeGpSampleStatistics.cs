// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mp4;

/// <summary>The sample table counts and media extent of a single video track.</summary>
/// <param name="Count">The total number of samples.</param>
/// <param name="TimingRuns">The number of consecutive sample groups with the same duration.</param>
/// <param name="SyncCount">The number of independently decodable samples.</param>
/// <param name="UniformSize">The common sample size, or zero when sizes vary.</param>
/// <param name="Duration">The total media duration in track clock units.</param>
/// <param name="MediaBytes">The total length of the coded pictures.</param>
internal readonly record struct ThreeGpSampleStatistics(int Count, int TimingRuns, int SyncCount, int UniformSize, ulong Duration, ulong MediaBytes);
