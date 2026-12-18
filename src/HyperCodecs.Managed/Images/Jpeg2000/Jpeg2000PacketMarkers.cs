// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The marker flags in Scod (T.800 Table A.13).</summary>
[Flags]
public enum Jpeg2000PacketMarkers
{
    /// <summary>Packets have no surrounding markers.</summary>
    None = 0,

    /// <summary>Write a start-of-packet (SOP) segment before each packet.</summary>
    Start = 1 << 1,

    /// <summary>Write an end-of-packet-header (EPH) marker after each packet header.</summary>
    EndHeader = 1 << 2,
}
