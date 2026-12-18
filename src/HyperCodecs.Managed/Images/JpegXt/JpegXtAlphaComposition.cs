// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.JpegXt;

/// <summary>Alpha interpretation and matte samples for straight RGBA conversion.</summary>
/// <param name="Mode">The specified alpha composition method.</param>
/// <param name="Red">The red matte component.</param>
/// <param name="Green">The green matte component.</param>
/// <param name="Blue">The blue matte component.</param>
internal readonly record struct JpegXtAlphaComposition(JpegXtAlphaMode Mode, ushort Red, ushort Green, ushort Blue)
{
    /// <summary>The byte offset of the matte components.</summary>
    private const int MatteOffset = sizeof(ushort);

    /// <summary>The byte offset of the final reserved field.</summary>
    private const int ReservedOffset = MatteOffset + ((JpegXtRedGreenBlueAlpha.Blue + 1) * sizeof(ushort));

    /// <summary>Reads the Part 9 alpha composition method.</summary>
    /// <param name="source">The AMUL box payload.</param>
    /// <returns>The composition parameters.</returns>
    /// <exception cref="InvalidDataException">The box length, reserved bits, or composition mode is invalid.</exception>
    internal static JpegXtAlphaComposition Read(ReadOnlySpan<byte> source)
    {
        const int ModeShift = 4;
        const byte ReservedMask = 0x0F;
        if (source.Length != ReservedOffset + sizeof(ushort) || (source[0] & ReservedMask) != 0
            || source[1] != 0 || BinaryPrimitives.ReadUInt16BigEndian(source[ReservedOffset..]) != 0)
        {
            throw new InvalidDataException("Invalid JPEG XT alpha composition box.");
        }

        var mode = (JpegXtAlphaMode)(source[0] >> ModeShift);
        if (mode > JpegXtAlphaMode.MatteRemoval)
        {
            throw new InvalidDataException("Invalid JPEG XT alpha composition method.");
        }

        var matte = source[MatteOffset..];
        return new(
            mode,
            BinaryPrimitives.ReadUInt16BigEndian(matte),
            BinaryPrimitives.ReadUInt16BigEndian(matte[sizeof(ushort)..]),
            BinaryPrimitives.ReadUInt16BigEndian(matte[(JpegXtRedGreenBlueAlpha.Blue * sizeof(ushort))..]));
    }
}
