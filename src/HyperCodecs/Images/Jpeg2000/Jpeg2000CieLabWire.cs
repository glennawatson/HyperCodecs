// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads and writes the fixed CIELab EP fields of T.801 M.11.7.4.1.</summary>
internal static class Jpeg2000CieLabWire
{
    /// <summary>The encoded size of the optional fields.</summary>
    internal const int Length = IlluminantOffset + sizeof(uint);

    /// <summary>The size of one encoded range and offset pair.</summary>
    private const int ChannelBytes = sizeof(uint) + sizeof(uint);

    /// <summary>The position of the b* channel's range and offset.</summary>
    private const int BlueYellowOffset = ChannelBytes + ChannelBytes;

    /// <summary>The position of the illuminant code.</summary>
    private const int IlluminantOffset = BlueYellowOffset + ChannelBytes;

    /// <summary>Reads the optional fields from a validated colour specification.</summary>
    /// <param name="payload">The complete CIELab EP payload.</param>
    /// <returns>The three native ranges and the illuminant code.</returns>
    internal static Jpeg2000CieLabParameters Read(ReadOnlySpan<byte> payload) =>
        new(ReadChannel(payload), ReadChannel(payload[ChannelBytes..]), ReadChannel(payload[BlueYellowOffset..]), BinaryPrimitives.ReadUInt32BigEndian(payload[IlluminantOffset..]));

    /// <summary>Writes the three channel definitions and the selected illuminant.</summary>
    /// <param name="parameters">The explicit CIELab declaration.</param>
    /// <param name="payload">The destination for the fixed-sized parameters.</param>
    internal static void Write(in Jpeg2000CieLabParameters parameters, Span<byte> payload)
    {
        WriteChannel(parameters.Lightness, payload);
        WriteChannel(parameters.A, payload[ChannelBytes..]);
        WriteChannel(parameters.B, payload[BlueYellowOffset..]);
        BinaryPrimitives.WriteUInt32BigEndian(payload[IlluminantOffset..], parameters.IlluminantCode);
    }

    /// <summary>Reads a range and offset in wire order.</summary>
    /// <param name="source">The encoded channel.</param>
    /// <returns>The channel's range and offset.</returns>
    private static Jpeg2000CieLabChannel ReadChannel(ReadOnlySpan<byte> source) =>
        new(BinaryPrimitives.ReadUInt32BigEndian(source), BinaryPrimitives.ReadUInt32BigEndian(source[sizeof(uint)..]));

    /// <summary>Writes a range and offset in wire order.</summary>
    /// <param name="channel">The channel's range and offset.</param>
    /// <param name="destination">The encoded channel destination.</param>
    private static void WriteChannel(Jpeg2000CieLabChannel channel, Span<byte> destination)
    {
        BinaryPrimitives.WriteUInt32BigEndian(destination, channel.Range);
        BinaryPrimitives.WriteUInt32BigEndian(destination[sizeof(uint)..], channel.Offset);
    }
}
