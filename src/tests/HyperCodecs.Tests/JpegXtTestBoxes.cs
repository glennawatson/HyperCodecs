// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.TestImages;

namespace HyperCodecs.Tests;

/// <summary>Builds the nested boxes of JPEG XT specification and alpha specification boxes.</summary>
internal static class JpegXtTestBoxes
{
    /// <summary>The bytes of a standard curve box.</summary>
    internal const int CurveBytes = 18;

    /// <summary>The offset of the second curve parameter.</summary>
    private const int SecondParameterOffset = 6;

    /// <summary>The shift from a table index to the high nibble.</summary>
    private const int IndexShift = 4;

    /// <summary>The curve type that maps linearly between two end points.</summary>
    private const byte LinearCurve = 5;

    /// <summary>The curve flag that rounds the end points.</summary>
    private const byte EndpointRounding = 0x10;

    /// <summary>The bytes of an alpha composition box.</summary>
    private const int CompositionBytes = 10;

    /// <summary>The offset of the green matte component.</summary>
    private const int GreenOffset = sizeof(ushort) + sizeof(ushort);

    /// <summary>The offset of the blue matte component.</summary>
    private const int BlueOffset = GreenOffset + sizeof(ushort);

    /// <summary>The shift of the composition mode.</summary>
    private const int ModeShift = 4;

    /// <summary>Writes an AMUL box.</summary>
    /// <param name="mode">The composition mode: 0 opaque, 1 straight, 2 premultiplied, 3 matte removal.</param>
    /// <param name="red">The matte red component.</param>
    /// <param name="green">The matte green component.</param>
    /// <param name="blue">The matte blue component.</param>
    /// <returns>The box.</returns>
    internal static byte[] Composition(int mode, ushort red, ushort green, ushort blue)
    {
        var content = new byte[CompositionBytes];
        content[0] = (byte)(mode << ModeShift);
        BinaryPrimitives.WriteUInt16BigEndian(content.AsSpan(sizeof(ushort)), red);
        BinaryPrimitives.WriteUInt16BigEndian(content.AsSpan(GreenOffset), green);
        BinaryPrimitives.WriteUInt16BigEndian(content.AsSpan(BlueOffset), blue);
        return JpegXtTestImages.Box("AMUL"u8, content);
    }

    /// <summary>Writes the standard curve that maps a byte to the unit interval.</summary>
    /// <param name="index">The table index named by the curve.</param>
    /// <returns>The curve content.</returns>
    internal static byte[] StandardCurve(int index)
    {
        var content = new byte[CurveBytes];
        content[0] = (byte)((index << IndexShift) | LinearCurve);
        content[1] = EndpointRounding;
        BinaryPrimitives.WriteInt32BigEndian(content.AsSpan(SecondParameterOffset), BitConverter.SingleToInt32Bits(1F / byte.MaxValue));
        return content;
    }

    /// <summary>Writes a box with the given four-character type.</summary>
    /// <param name="type">The type.</param>
    /// <param name="content">The content.</param>
    /// <returns>The box.</returns>
    internal static byte[] Box(string type, ReadOnlySpan<byte> content) => JpegXtTestImages.Box(System.Text.Encoding.ASCII.GetBytes(type), content);

    /// <summary>Joins boxes into one specification payload.</summary>
    /// <param name="boxes">The boxes.</param>
    /// <returns>The payload.</returns>
    internal static byte[] Join(params byte[][] boxes) => [.. boxes.SelectMany(static box => box)];
}
