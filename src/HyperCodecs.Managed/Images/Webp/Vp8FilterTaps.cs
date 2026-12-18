// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The four nearest samples straddling a VP8 loop filter edge.</summary>
/// <param name="SecondBefore">The second sample before the edge.</param>
/// <param name="ClosestBefore">The closest sample before the edge.</param>
/// <param name="ClosestAfter">The closest sample after the edge.</param>
/// <param name="SecondAfter">The second sample after the edge.</param>
internal readonly record struct Vp8FilterTaps(int SecondBefore, int ClosestBefore, int ClosestAfter, int SecondAfter);
