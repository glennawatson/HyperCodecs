// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Flac;

/// <summary>Measurements of one fixed predictor's folded residuals.</summary>
/// <param name="Sum">The sum of the folded values, or -1 if a residual is not representable.</param>
/// <param name="Maximum">The largest folded value, which determines the escape width.</param>
internal readonly record struct FlacResidualStatistics(long Sum, uint Maximum);
