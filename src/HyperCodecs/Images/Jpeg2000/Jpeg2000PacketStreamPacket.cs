// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A packet whose header can be inline or stored in a separate marker segment.</summary>
/// <param name="header">The byte containing the packet presence bit and subsequent header bytes.</param>
/// <param name="body">The body part after any SOP, including the header when it is inline.</param>
/// <param name="offset">The codestream position of the body range.</param>
/// <param name="prefix">The bytes consumed by SOP in the body part.</param>
/// <param name="packed">Whether the body is separate from the header.</param>
/// <param name="deferredStart">Whether an SOP for a later packet was encountered at a PPT part boundary.</param>
internal readonly ref struct Jpeg2000PacketStreamPacket(ReadOnlySpan<byte> header, ReadOnlySpan<byte> body, int offset, int prefix, bool packed, bool deferredStart)
{
    /// <summary>Gets the bytes beginning at the packet presence bit.</summary>
    internal ReadOnlySpan<byte> Header { get; } = header;

    /// <summary>Gets the bytes after the optional SOP in the body part.</summary>
    internal ReadOnlySpan<byte> Body { get; } = body;

    /// <summary>Gets the codestream position of the body range.</summary>
    internal int Offset { get; } = offset;

    /// <summary>Gets the bytes consumed by the optional SOP.</summary>
    internal int Prefix { get; } = prefix;

    /// <summary>Gets whether the header is stored outside of the packet body.</summary>
    internal bool Packed { get; } = packed;

    /// <summary>Gets whether the SOP at the body boundary belongs to a later packet.</summary>
    internal bool DeferredStart { get; } = deferredStart;

    /// <summary>Gets whether the physical end can cut through this packet.</summary>
    internal bool Abbreviated { get; init; }
}
