// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The decoded lengths of an inline or packed JPEG 2000 packet.</summary>
/// <param name="Header">The header bytes including any EPH.</param>
/// <param name="Body">The body bytes excluding SOP.</param>
internal readonly record struct Jpeg2000LayerPacketLength(int Header, int Body)
{
    /// <summary>Gets the nonfatal packet result for a physical cut in an embedded stream.</summary>
    internal static Jpeg2000LayerPacketLength Incomplete => new(-1, 0);

    /// <summary>Gets whether both lengths are available.</summary>
    internal bool IsComplete => Header >= 0;
}
