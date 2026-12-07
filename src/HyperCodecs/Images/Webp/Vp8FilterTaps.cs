// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The four nearest samples straddling a VP8 loop filter edge.</summary>
/// <param name="P1">The second sample before the edge.</param>
/// <param name="P0">The closest sample before the edge.</param>
/// <param name="Q0">The closest sample after the edge.</param>
/// <param name="Q1">The second sample after the edge.</param>
internal readonly record struct Vp8FilterTaps(int P1, int P0, int Q0, int Q1);
