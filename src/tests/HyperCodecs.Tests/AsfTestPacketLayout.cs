// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>How a test data packet is laid out.</summary>
/// <param name="Size">The bytes in the packet, padding included.</param>
/// <param name="Multiple">Whether the packet holds a payload count and several payloads.</param>
/// <param name="ErrorCorrection">Whether the packet starts with two bytes of error correction data.</param>
/// <param name="WritePacketLength">Whether the packet states its own length.</param>
/// <param name="WritePadding">Whether the packet states its padding length.</param>
/// <param name="SendTime">The packet's send time in milliseconds.</param>
internal readonly record struct AsfTestPacketLayout(int Size, bool Multiple, bool ErrorCorrection, bool WritePacketLength, bool WritePadding, int SendTime)
{
    /// <summary>Gets the layout of the packets most tests use: several payloads, padding stated, no packet length.</summary>
    /// <param name="size">The bytes in the packet.</param>
    /// <returns>The layout.</returns>
    internal static AsfTestPacketLayout MultiplePayloads(int size) => new(size, true, false, false, true, 0);

    /// <summary>Gets the layout of a packet with one payload that takes the rest of the packet, padding stated.</summary>
    /// <param name="size">The bytes in the packet.</param>
    /// <returns>The layout.</returns>
    internal static AsfTestPacketLayout SinglePayload(int size) => new(size, false, false, false, true, 0);
}
