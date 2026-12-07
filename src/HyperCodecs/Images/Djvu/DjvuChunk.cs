// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Djvu;

/// <summary>An IFF chunk bounded by its enclosing container.</summary>
/// <param name="Id">The big-endian four-byte identifier.</param>
/// <param name="Offset">The absolute offset of the payload.</param>
/// <param name="Length">The payload length, excluding alignment.</param>
internal readonly record struct DjvuChunk(uint Id, int Offset, int Length)
{
    /// <summary>The fixed identifier and length fields.</summary>
    internal const int HeaderLength = sizeof(uint) + sizeof(uint);

    /// <summary>Gets the absolute offset immediately after the payload.</summary>
    internal int End => Offset + Length;

    /// <summary>Reads a chunk without crossing the end of the enclosing form.</summary>
    /// <param name="source">The document truncated to the enclosing form end.</param>
    /// <param name="offset">The absolute offset of the chunk header.</param>
    /// <returns>The bounded payload.</returns>
    /// <exception cref="InvalidDataException">The header or payload extends past the enclosing form.</exception>
    internal static DjvuChunk Read(ReadOnlySpan<byte> source, int offset)
    {
        if ((uint)offset > (uint)source.Length || source.Length - offset < HeaderLength)
        {
            throw new InvalidDataException("The DjVu chunk header is truncated.");
        }

        var id = BinaryPrimitives.ReadUInt32BigEndian(source[offset..]);
        var length = BinaryPrimitives.ReadUInt32BigEndian(source[(offset + sizeof(uint))..]);
        var payload = offset + HeaderLength;
        if (length > source.Length - payload)
        {
            throw new InvalidDataException("A DjVu chunk extends outside its enclosing form.");
        }

        return new(id, payload, (int)length);
    }

    /// <summary>Returns the form type or rejects a truncated form.</summary>
    /// <param name="source">The document holding this chunk.</param>
    /// <returns>The big-endian four-byte form type.</returns>
    /// <exception cref="InvalidDataException">The form type is truncated.</exception>
    internal uint ReadFormType(ReadOnlySpan<byte> source)
    {
        if (Length < sizeof(uint))
        {
            throw new InvalidDataException("The DjVu form type is truncated.");
        }

        return BinaryPrimitives.ReadUInt32BigEndian(source[Offset..]);
    }

    /// <summary>Advances to the next even byte boundary, if another chunk follows.</summary>
    /// <param name="source">The document truncated to the enclosing form end.</param>
    /// <returns>The next chunk offset, or the end of the enclosing form.</returns>
    /// <exception cref="InvalidDataException">The required alignment byte is not zero.</exception>
    internal int GetNextOffset(ReadOnlySpan<byte> source)
    {
        if ((End & 1) == 0 || End == source.Length)
        {
            return End;
        }

        if (source[End] != 0)
        {
            throw new InvalidDataException("The DjVu chunk alignment byte is not zero.");
        }

        return End + 1;
    }
}
