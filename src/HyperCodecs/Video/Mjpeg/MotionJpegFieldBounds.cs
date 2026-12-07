// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Mjpeg;

/// <summary>Locates one field and its optional successor in a QuickTime Motion JPEG sample.</summary>
/// <param name="Length">The JPEG data length excluding padding.</param>
/// <param name="PaddedLength">The data length including any hardware padding.</param>
/// <param name="Next">The offset from this field to the next one, or zero for the last field.</param>
internal readonly record struct MotionJpegFieldBounds(int Length, int PaddedLength, int Next)
{
    /// <summary>The size fields start after the reserved word and Motion JPEG tag.</summary>
    internal const int SizeOffset = sizeof(ulong);

    /// <summary>Validates the ranges that split a sample into independent fields.</summary>
    /// <param name="header">The field header holding the size values.</param>
    /// <param name="available">The bytes remaining in the sample from this field's start.</param>
    /// <param name="headerEnd">The first byte after the field's header.</param>
    /// <returns>The checked field sizes and optional next field offset.</returns>
    /// <exception cref="InvalidDataException">A field extent does not fit its sample.</exception>
    internal static MotionJpegFieldBounds Read(ReadOnlySpan<byte> header, int available, int headerEnd)
    {
        var sizes = header[SizeOffset..];
        var length = BinaryPrimitives.ReadUInt32BigEndian(sizes);
        var padded = BinaryPrimitives.ReadUInt32BigEndian(sizes[sizeof(uint)..]);
        var next = BinaryPrimitives.ReadUInt32BigEndian(sizes[sizeof(ulong)..]);
        if (length <= headerEnd || length > padded || padded > available || (next != 0 && (next < padded || next >= available)))
        {
            throw new InvalidDataException("A QuickTime Motion JPEG field exceeds its sample bounds.");
        }

        return new((int)length, (int)padded, (int)next);
    }
}
