// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp8;

/// <summary>The mode retained for neighbors and the filter's internal edge decision.</summary>
/// <param name="Motion">The retained motion reference and selected vector.</param>
/// <param name="FilterMode">The prediction-specific loop-filter adjustment index.</param>
/// <param name="FilterInside">Whether to apply filtering on internal block edges.</param>
internal readonly record struct Vp8MacroblockResult(Vp8MotionBlock Motion, int FilterMode, bool FilterInside);
