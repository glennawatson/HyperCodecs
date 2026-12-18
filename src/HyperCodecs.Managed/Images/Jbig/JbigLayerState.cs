// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig;

/// <summary>Model state that survives from one stripe to the next.</summary>
/// <param name="FirstRow">The first row available after the last reset.</param>
/// <param name="AdaptiveX">The adaptive pixel's horizontal offset.</param>
/// <param name="AdaptiveY">The adaptive pixel's vertical offset.</param>
/// <param name="Typical">Whether the last row was predicted.</param>
internal readonly record struct JbigLayerState(int FirstRow, int AdaptiveX, int AdaptiveY, bool Typical);
