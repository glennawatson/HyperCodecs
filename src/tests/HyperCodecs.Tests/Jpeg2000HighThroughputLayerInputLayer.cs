// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Holds the contribution lengths for the block in this quality layer.</summary>
/// <param name="Segments">The segments in header field order.</param>
internal sealed record Jpeg2000HighThroughputLayerInputLayer(Jpeg2000HighThroughputLayerInputSegment[] Segments);
