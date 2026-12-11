// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Constructs ICC lookup profiles with independent affine colour axes.</summary>
internal static class IccLookupTestInput
{
    /// <summary>The number of cyan-magenta-yellow-black inputs.</summary>
    internal const int Channels = 4;

    /// <summary>The byte offset of the first tag.</summary>
    internal const int TagOffset = 144;

    /// <summary>The number of profile connection space outputs.</summary>
    internal const int Outputs = 3;

    /// <summary>The offset of the input channel count in a tag.</summary>
    private const int InputOffset = 8;

    /// <summary>The offset of the output channel count in a tag.</summary>
    private const int OutputOffset = InputOffset + 1;

    /// <summary>The offset of the colour lookup table length per axis.</summary>
    private const int GridOffset = OutputOffset + 1;

    /// <summary>The length of the legacy 8-bit tag header.</summary>
    private const int Header = 48;

    /// <summary>The number of intervals per axis in the test grid.</summary>
    private const int Points = 2;

    /// <summary>The multiplicative difference between matching byte and word codes.</summary>
    private const int WideFactor = 257;

    /// <summary>Creates a synthetic profile with one A2B0 tag.</summary>
    /// <param name="wide">Whether to write the ICC lut16Type layout.</param>
    /// <param name="lab">Whether to use legal Lab codes rather than XYZ.</param>
    /// <returns>The complete ICC profile.</returns>
    internal static byte[] Create(bool wide, bool lab) => Create(wide, lab, "CMYK"u8, Channels);

    /// <summary>Creates a synthetic profile with a given device colour space and one A2B0 tag.</summary>
    /// <param name="wide">Whether to write the ICC lut16Type layout.</param>
    /// <param name="lab">Whether to encode Lab rather than XYZ.</param>
    /// <param name="device">The four-byte device signature.</param>
    /// <param name="channels">The device's number of channels.</param>
    /// <returns>The complete ICC profile.</returns>
    internal static byte[] Create(bool wide, bool lab, ReadOnlySpan<byte> device, int channels)
    {
        const int WideHeader = Header + sizeof(ushort) + sizeof(ushort);
        var bytes = wide ? sizeof(ushort) : 1;
        var entries = wide ? Points : byte.MaxValue + 1;
        var start = wide ? WideHeader : Header;
        var length = start + ((((channels + Outputs) * entries) + ((1 << channels) * Outputs)) * bytes);
        var profile = CreateProfile(length, device, lab);
        FillTag(profile.AsSpan(TagOffset), new(channels, wide, lab), entries, bytes, start);
        return profile;
    }

    /// <summary>Wraps space for one original A2B0 payload in an ICC v4 profile.</summary>
    /// <param name="length">The length of the tag, excluding profile alignment padding.</param>
    /// <param name="device">The four-byte device colour space signature.</param>
    /// <param name="lab">Whether the profile connection space is Lab.</param>
    /// <returns>The profile with an empty payload.</returns>
    internal static byte[] CreateProfile(int length, ReadOnlySpan<byte> device, bool lab)
    {
        const int SpaceOffset = 12;
        const int SignatureOffset = 36;
        const int IlluminantOffset = 68;
        const int TagDirectory = 128;
        const byte Version = 4;
        const uint D50X = 0xF6D6;
        const uint D50Y = 0x10000;
        const uint D50Z = 0xD32D;
        const int AlignMask = sizeof(uint) - 1;
        var profile = new byte[(TagOffset + length + AlignMask) & ~AlignMask];
        BinaryPrimitives.WriteUInt32BigEndian(profile, (uint)profile.Length);
        profile[InputOffset] = Version;
        "prtr"u8.CopyTo(profile.AsSpan(SpaceOffset));
        device.CopyTo(profile.AsSpan(SpaceOffset + sizeof(uint)));
        (lab ? "Lab "u8 : "XYZ "u8).CopyTo(profile.AsSpan(SpaceOffset + sizeof(ulong)));
        "acsp"u8.CopyTo(profile.AsSpan(SignatureOffset));
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(IlluminantOffset), D50X);
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(IlluminantOffset + sizeof(uint)), D50Y);
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(IlluminantOffset + sizeof(ulong)), D50Z);
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(TagDirectory), 1);
        "A2B0"u8.CopyTo(profile.AsSpan(TagDirectory + sizeof(uint)));
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(TagDirectory + sizeof(ulong)), TagOffset);
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(TagOffset - sizeof(uint)), (uint)length);
        return profile;
    }

    /// <summary>Writes the identity tone tables around the affine test grid.</summary>
    /// <param name="tag">The complete ICC lookup tag.</param>
    /// <param name="shape">The device channels, precision and connection space.</param>
    /// <param name="entries">The number of tone response entries per channel.</param>
    /// <param name="bytes">The byte width of each code.</param>
    /// <param name="offset">The first entry after the header.</param>
    private static void FillTag(Span<byte> tag, LookupShape shape, int entries, int bytes, int offset)
    {
        var (channels, wide, lab) = shape;
        (wide ? "mft2"u8 : "mft1"u8).CopyTo(tag);
        tag[InputOffset] = (byte)channels;
        tag[OutputOffset] = Outputs;
        tag[GridOffset] = Points;
        "\0\u0001\0\0"u8.CopyTo(tag[(GridOffset + Points)..]);
        "\0\u0001\0\0"u8.CopyTo(tag[(GridOffset + Points + (sizeof(uint) * Channels))..]);
        "\0\u0001\0\0"u8.CopyTo(tag[(Header - sizeof(uint))..]);
        if (wide)
        {
            BinaryPrimitives.WriteUInt16BigEndian(tag[Header..], Points);
            BinaryPrimitives.WriteUInt16BigEndian(tag[(Header + sizeof(ushort))..], Points);
        }

        var inputBytes = entries * channels * bytes;
        var data = tag[offset..];
        WriteCurves(data[..inputBytes], bytes);
        var grid = data[inputBytes..];
        for (var node = 0; node < (1 << channels); node++)
        {
            WriteNode(grid.Slice(node * Outputs * bytes, Outputs * bytes), node, bytes, lab);
        }

        WriteCurves(grid[((1 << channels) * Outputs * bytes)..], bytes);
    }

    /// <summary>Writes a node with channel-dependent XYZ values or neutral Lab values.</summary>
    /// <param name="output">Storage for three output codes.</param>
    /// <param name="node">The node in last-input-fastest order.</param>
    /// <param name="bytes">The byte width of one code.</param>
    /// <param name="lab">Whether to generate a neutral Lab ramp.</param>
    private static void WriteNode(Span<byte> output, int node, int bytes, bool lab)
    {
        const int CyanShift = 3;
        const int MagentaShift = 2;
        const int CyanSlope = 24;
        const int MagentaSlope = 18;
        const int YellowSlope = 31;
        const int BlackSlope = 8;
        const int BaseCode = 32;
        const int NeutralChroma = 128;
        var cyan = node >> CyanShift;
        var magenta = (node >> MagentaShift) & 1;
        var yellow = (node >> 1) & 1;
        var first = BaseCode + (cyan * CyanSlope) + ((node & 1) * BlackSlope);
        var second = lab ? NeutralChroma : BaseCode + (magenta * MagentaSlope);
        var third = lab ? NeutralChroma : BaseCode + (yellow * YellowSlope);
        var wideFactor = lab ? byte.MaxValue + 1 : WideFactor;
        var factor = bytes == 1 ? 1 : wideFactor;
        WriteCode(output, bytes, first * factor);
        WriteCode(output[bytes..], bytes, second * factor);
        WriteCode(output[(bytes + bytes)..], bytes, third * factor);
    }

    /// <summary>Writes one or more concatenated identity curves.</summary>
    /// <param name="output">The curves to fill.</param>
    /// <param name="bytes">The byte width of each code.</param>
    private static void WriteCurves(Span<byte> output, int bytes)
    {
        if (bytes == 1)
        {
            for (var index = 0; index < output.Length; index++)
            {
                output[index] = (byte)index;
            }

            return;
        }

        const int CurveBytes = Points * sizeof(ushort);
        for (var offset = 0; offset < output.Length; offset += CurveBytes)
        {
            BinaryPrimitives.WriteUInt16BigEndian(output[(offset + sizeof(ushort))..], ushort.MaxValue);
        }
    }

    /// <summary>Writes one code in the selected ICC precision.</summary>
    /// <param name="destination">The span beginning at the code.</param>
    /// <param name="bytes">The number of bytes to write.</param>
    /// <param name="code">The sample value.</param>
    private static void WriteCode(Span<byte> destination, int bytes, int code)
    {
        if (bytes == 1)
        {
            destination[0] = (byte)code;
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(destination, (ushort)code);
        }
    }

    /// <summary>The dimensions and format of a synthetic ICC lookup tag.</summary>
    /// <param name="Channels">The device colour channels.</param>
    /// <param name="Wide">Whether table entries use two bytes.</param>
    /// <param name="Lab">Whether the connection space is Lab.</param>
    private readonly record struct LookupShape(int Channels, bool Wide, bool Lab);
}
