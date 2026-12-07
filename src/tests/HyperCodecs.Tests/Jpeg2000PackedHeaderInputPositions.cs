// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The locations of the two physical PPM marker segments.</summary>
/// <param name="First">The first marker position in the stream.</param>
/// <param name="Second">The second marker position in the stream.</param>
internal readonly record struct Jpeg2000PackedHeaderInputPositions(int First, int Second);
