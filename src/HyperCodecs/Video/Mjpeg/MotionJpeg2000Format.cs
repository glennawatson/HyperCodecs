// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Mp4;

namespace HyperCodecs.Mjpeg;

/// <summary>Describes the field order, optional codestream prefix and colour space of an MJ2 sample entry.</summary>
/// <param name="FieldCount">The number of codestreams in one sample.</param>
/// <param name="BottomFirst">Whether the second output line belongs to the first stored field.</param>
/// <param name="ColorSpace">The enumerated colour space, or zero if undeclared.</param>
/// <param name="Prefix">The initial codestream bytes shared by the sample's fields.</param>
internal readonly record struct MotionJpeg2000Format(int FieldCount, bool BottomFirst, uint ColorSpace, ReadOnlyMemory<byte> Prefix)
{
    /// <summary>The coding order in which the bottom field occurs before the top field.</summary>
    private const byte BottomFieldFirst = 6;

    /// <summary>The size of a field coding box payload.</summary>
    private const int FieldDescriptionSize = 2;

    /// <summary>The offset of the enum colour space in a JP2 colour declaration.</summary>
    private const int EnumOffset = 3;

    /// <summary>Reads the colour space and codestream layout from the track's sample entry boxes.</summary>
    /// <param name="configuration">The visual sample entry's child boxes.</param>
    /// <returns>The layout and a borrowed view of the optional prefix.</returns>
    /// <exception cref="InvalidDataException">The field count, order or prefix is invalid.</exception>
    internal static MotionJpeg2000Format Read(ReadOnlyMemory<byte> configuration)
    {
        var data = configuration.Span;
        var count = 1;
        var bottomFirst = false;
        if (Mp4Boxes.TryFind(data, 0, data.Length, Mp4Boxes.Type("fiel"u8), out var fields))
        {
            var payload = data[fields.Start..fields.End];
            if (payload.Length != FieldDescriptionSize || payload[0] is < 1 or > FieldDescriptionSize || payload[1] is not (0 or 1 or BottomFieldFirst))
            {
                throw new InvalidDataException("The Motion JPEG 2000 field coding box is invalid.");
            }

            count = payload[0];
            bottomFirst = payload[1] == BottomFieldFirst;
        }

        var header = Mp4Boxes.TryFind(data, 0, data.Length, Mp4Boxes.Type("jp2h"u8), out var headerBox) ? data[headerBox.Start..headerBox.End] : [];
        var prefix = Mp4Boxes.TryFind(data, 0, data.Length, Mp4Boxes.Type("jp2x"u8), out var extensionBox) ? configuration[extensionBox.Start..extensionBox.End] : default;
        return new(count, bottomFirst, ReadColor(header), prefix);
    }

    /// <summary>Reads an enumerated JP2 colour space in a track or sample header.</summary>
    /// <param name="header">The contents of the JP2 header box.</param>
    /// <returns>The colour-space identifier or zero when not declared.</returns>
    /// <exception cref="InvalidDataException">The colour declaration is incomplete.</exception>
    /// <exception cref="NotSupportedException">The declaration requires an embedded profile.</exception>
    internal static uint ReadColor(ReadOnlySpan<byte> header)
    {
        if (!Mp4Boxes.TryFind(header, 0, header.Length, Mp4Boxes.Type("colr"u8), out var color))
        {
            return 0;
        }

        var payload = header[color.Start..color.End];
        if (payload.Length < EnumOffset)
        {
            throw new InvalidDataException("The Motion JPEG 2000 colour declaration is truncated.");
        }

        if (payload[0] != (byte)Jpeg2000ColorMethod.Enumerated)
        {
            throw new NotSupportedException("Motion JPEG 2000 video with an embedded colour profile is not supported.");
        }

        if (payload.Length < EnumOffset + sizeof(uint))
        {
            throw new InvalidDataException("The Motion JPEG 2000 colour enumeration is truncated.");
        }

        return BinaryPrimitives.ReadUInt32BigEndian(payload[EnumOffset..]);
    }
}
