// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.Asf;

/// <summary>Reads the header extension object for the extended stream properties it holds.</summary>
internal static class AsfHeaderExtensionReader
{
    /// <summary>The bytes of the extension object's data before its sub-objects: a reserved identifier, a reserved word and the sub-objects' size.</summary>
    private const int PrefixLength = 22;

    /// <summary>The offset of the sub-objects' size in the extension object's data.</summary>
    private const int DataSizeField = 18;

    /// <summary>The bytes of an extended stream properties object's data that hold the fields this reader uses.</summary>
    private const int ExtendedLength = 60;

    /// <summary>The offset of the stream number in an extended stream properties object's data.</summary>
    private const int StreamNumberField = 48;

    /// <summary>The offset of the average time of a frame in an extended stream properties object's data.</summary>
    private const int FrameTimeField = 52;

    /// <summary>The 100 nanosecond units in a second.</summary>
    private const double UnitsPerSecond = 10_000_000;

    /// <summary>Reads the extended stream properties of a header extension object.</summary>
    /// <param name="window">The file.</param>
    /// <param name="extension">The header extension object, which must lie within the file.</param>
    /// <param name="frameSeconds">Receives the seconds a media object lasts for each stream number that says; other entries are left alone.</param>
    internal static void Read(FileWindow window, AsfObjectHeader extension, Span<double> frameSeconds)
    {
        if (extension.Size - AsfObjectHeader.Length < PrefixLength)
        {
            return;
        }

        var start = extension.Data + PrefixLength;
        var end = Math.Min(extension.Next, start + BinaryPrimitives.ReadUInt32LittleEndian(window.Get(extension.Data + DataSizeField, sizeof(uint))));
        for (var child = AsfObjectHeader.Read(window, start, end); child is { } current && current.FitsWithin(end); child = AsfObjectHeader.Read(window, current.Next, end))
        {
            if (current.Identifier == AsfGuids.ExtendedStreamProperties)
            {
                ReadExtended(window, current, frameSeconds);
            }
        }
    }

    /// <summary>Reads one extended stream properties object.</summary>
    /// <param name="window">The file.</param>
    /// <param name="header">The object.</param>
    /// <param name="frameSeconds">Receives the seconds a media object lasts.</param>
    private static void ReadExtended(FileWindow window, AsfObjectHeader header, Span<double> frameSeconds)
    {
        if (header.Size - AsfObjectHeader.Length < ExtendedLength)
        {
            return;
        }

        var data = window.Get(header.Data, ExtendedLength);
        var number = BinaryPrimitives.ReadUInt16LittleEndian(data[StreamNumberField..]);
        if (number is > 0 and < AsfStream.Slots)
        {
            frameSeconds[number] = BinaryPrimitives.ReadUInt64LittleEndian(data[FrameTimeField..]) / UnitsPerSecond;
        }
    }
}
