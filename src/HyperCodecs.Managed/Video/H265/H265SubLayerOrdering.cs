// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>The decoded picture buffer limits that decide when a decoded picture may be output.</summary>
/// <param name="MaximumDecodedPictureBuffering">The most pictures held in the buffer.</param>
/// <param name="MaximumNumberReorder">The most pictures that may come before another in decoding order and after it in output order.</param>
/// <param name="MaximumLatencyIncreasePlus1">Zero for no limit, otherwise one more than the extra pictures that may wait for output.</param>
[DebuggerDisplay("H265SubLayerOrdering: {MaximumDecodedPictureBuffering}, {MaximumNumberReorder}")]
public readonly record struct H265SubLayerOrdering(int MaximumDecodedPictureBuffering, int MaximumNumberReorder, int MaximumLatencyIncreasePlus1);
