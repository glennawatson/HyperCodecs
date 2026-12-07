// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Locates the first markers in each scope for malformed-input tests.</summary>
/// <param name="Main">The first main-header QCC.</param>
/// <param name="Part">The SOT marker.</param>
/// <param name="Tile">The first tile-header marker.</param>
internal readonly record struct Jpeg2000ComponentInputMarkerPositions(int Main, int Part, int Tile);
