// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Describes a synthetic segment length field and the associated packet data.</summary>
/// <param name="Passes">The number of passes covered by this field.</param>
/// <param name="Bytes">The bytes contributed by this packet.</param>
internal sealed record Jpeg2000HighThroughputLayerInputSegment(int Passes, byte[] Bytes);
