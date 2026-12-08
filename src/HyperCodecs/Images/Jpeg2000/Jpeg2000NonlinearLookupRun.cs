// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A consecutive range of biased coded samples with a monotone decoded value.</summary>
/// <param name="First">The first coded sample in the range.</param>
/// <param name="Last">The last coded sample in the range.</param>
/// <param name="Descending">Whether the decoded value is nonincreasing.</param>
internal readonly record struct Jpeg2000NonlinearLookupRun(long First, long Last, bool Descending);
