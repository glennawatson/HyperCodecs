// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Mp4;

/// <summary>Writes length-prefixed ISO base media boxes to a forward-only destination.</summary>
internal static class Mp4BoxOutput
{
    /// <summary>Gets the number of bytes occupied by a box.</summary>
    /// <param name="payloadBytes">The bytes after the box header.</param>
    /// <returns>The combined header and payload length.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong Size(ulong payloadBytes) => payloadBytes + (uint)HeaderLength(payloadBytes);

    /// <summary>Gets the header length required for the given payload.</summary>
    /// <param name="payloadBytes">The bytes after the box header.</param>
    /// <returns>The length of the basic or extended header.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int HeaderLength(ulong payloadBytes) =>
        payloadBytes <= uint.MaxValue - Mp4Boxes.HeaderSize ? Mp4Boxes.HeaderSize : Mp4Boxes.LargeHeaderSize;

    /// <summary>Writes a basic or extended box header.</summary>
    /// <param name="destination">The output for the file.</param>
    /// <param name="type">The box type.</param>
    /// <param name="payloadBytes">The bytes to follow.</param>
    internal static void WriteHeader(IBufferWriter<byte> destination, uint type, ulong payloadBytes)
    {
        var headerBytes = HeaderLength(payloadBytes);
        var header = destination.GetSpan(headerBytes);
        var size = payloadBytes + (uint)headerBytes;
        BinaryPrimitives.WriteUInt32BigEndian(header, headerBytes == Mp4Boxes.HeaderSize ? (uint)size : 1U);
        BinaryPrimitives.WriteUInt32BigEndian(header[sizeof(uint)..], type);
        if (headerBytes == Mp4Boxes.LargeHeaderSize)
        {
            BinaryPrimitives.WriteUInt64BigEndian(header[Mp4Boxes.HeaderSize..], size);
        }

        destination.Advance(headerBytes);
    }

    /// <summary>Gets a zeroed small box payload to fill, without advancing the writer.</summary>
    /// <param name="destination">The output for the file.</param>
    /// <param name="type">The box type.</param>
    /// <param name="payloadBytes">The bytes in the small payload.</param>
    /// <returns>The payload, with its box header already prepared. Advance by the full box size after filling it.</returns>
    internal static Span<byte> BeginFixedBox(IBufferWriter<byte> destination, uint type, int payloadBytes)
    {
        var size = Mp4Boxes.HeaderSize + payloadBytes;
        var bytes = destination.GetSpan(size)[..size];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)size);
        BinaryPrimitives.WriteUInt32BigEndian(bytes[sizeof(uint)..], type);
        var payload = bytes[Mp4Boxes.HeaderSize..];
        payload.Clear();
        return payload;
    }
}
