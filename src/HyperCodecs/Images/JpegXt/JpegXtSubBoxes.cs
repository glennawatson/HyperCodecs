// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.JpegXt;

/// <summary>Reads nested JPEG XT boxes from a completed specification box.</summary>
internal static class JpegXtSubBoxes
{
    /// <summary>The byte length of a regular box header.</summary>
    private const int HeaderBytes = sizeof(uint) + sizeof(uint);

    /// <summary>Reads the next box and removes it from the unread span.</summary>
    /// <param name="source">The remaining encoded subboxes.</param>
    /// <param name="type">The next box type.</param>
    /// <returns>The box content without its length and type fields.</returns>
    /// <exception cref="InvalidDataException">The subbox length is invalid.</exception>
    internal static ReadOnlySpan<byte> Read(scoped ref ReadOnlySpan<byte> source, out JpegXtBoxType type)
    {
        if (source.Length < HeaderBytes)
        {
            throw new InvalidDataException("Truncated JPEG XT subbox header.");
        }

        var length = (ulong)BinaryPrimitives.ReadUInt32BigEndian(source);
        type = (JpegXtBoxType)BinaryPrimitives.ReadUInt32BigEndian(source[sizeof(uint)..]);
        var header = HeaderBytes;
        if (length == 1)
        {
            header += sizeof(ulong);
            if (source.Length < header)
            {
                throw new InvalidDataException("Truncated extended JPEG XT subbox length.");
            }

            length = BinaryPrimitives.ReadUInt64BigEndian(source[HeaderBytes..]);
        }

        if (length < (uint)header || length > (uint)source.Length)
        {
            throw new InvalidDataException("Invalid JPEG XT subbox length.");
        }

        var payload = source[header..(int)length];
        source = source[(int)length..];
        return payload;
    }
}
