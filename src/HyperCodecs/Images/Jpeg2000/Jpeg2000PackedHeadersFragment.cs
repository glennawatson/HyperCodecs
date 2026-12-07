// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Locates a packed header fragment in the input.</summary>
/// <param name="Offset">The start of the packed header bytes.</param>
/// <param name="Length">The number of packed bytes.</param>
/// <param name="Next">The one-based index of the next fragment for this tile or part.</param>
/// <param name="Part">The tile-part number in which these bytes first become available.</param>
internal readonly record struct Jpeg2000PackedHeadersFragment(int Offset, int Length, int Next, byte Part);
