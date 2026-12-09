// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>The thresholds of the weak deblocking filter.</summary>
/// <param name="ClippingThreshold">The clipping threshold.</param>
/// <param name="FilterPrecedingSecond">Whether the second sample on the P side may change.</param>
/// <param name="FilterFollowingSecond">Whether the second sample on the Q side may change.</param>
/// <param name="Maximum">The largest sample value.</param>
internal readonly record struct H265WeakLimits(int ClippingThreshold, bool FilterPrecedingSecond, bool FilterFollowingSecond, int Maximum);
