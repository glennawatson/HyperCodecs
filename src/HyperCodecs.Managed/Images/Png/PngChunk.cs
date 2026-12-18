// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Checksums;

namespace HyperCodecs.Images.Png;

/// <summary>The position and type of a validated PNG chunk.</summary>
/// <param name="Type">The four-letter chunk type as a big-endian integer.</param>
/// <param name="Offset">The position of the data.</param>
/// <param name="Length">The length of the data.</param>
internal readonly record struct PngChunk(uint Type, int Offset, int Length)
{
    /// <summary>The IHDR chunk type.</summary>
    internal const uint Header = 0x49484452;

    /// <summary>The PLTE chunk type.</summary>
    internal const uint Palette = 0x504C5445;

    /// <summary>The tRNS chunk type.</summary>
    internal const uint Transparency = 0x74524E53;

    /// <summary>The IDAT chunk type.</summary>
    internal const uint ImageData = 0x49444154;

    /// <summary>The IEND chunk type.</summary>
    internal const uint End = 0x49454E44;

    /// <summary>The start of the data relative to the start of a chunk.</summary>
    internal const int DataOffset = sizeof(uint) + sizeof(uint);

    /// <summary>The total byte count of the length, type and check fields.</summary>
    private const int Framing = DataOffset + sizeof(uint);

    /// <summary>The case bit of the first letter, set for ancillary chunks.</summary>
    private const uint AncillaryBit = 0x20000000;

    /// <summary>The bit that distinguishes lowercase ASCII letters from uppercase.</summary>
    private const byte LowercaseBit = 0x20;

    /// <summary>The shift to the next character in a chunk type.</summary>
    private const int CharacterBits = 8;

    /// <summary>Gets a value indicating whether decoders can skip the chunk if they do not recognise its type.</summary>
    internal bool IsAncillary => (Type & AncillaryBit) != 0 && HasOnlyLetters(Type);

    /// <summary>Validates the chunk layout and cyclic redundancy check defined by PNG (2003) sections 5.3–5.5, then advances past it.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="position">The current chunk boundary.</param>
    /// <param name="cancellationToken">Cancels chunk validation.</param>
    /// <returns>The validated chunk.</returns>
    /// <exception cref="InvalidDataException">The chunk is truncated or its checksum does not match.</exception>
    internal static PngChunk Read(ReadOnlySpan<byte> source, ref int position, CancellationToken cancellationToken)
    {
        var remaining = source[position..];
        if (remaining.Length < Framing)
        {
            throw new InvalidDataException("Truncated PNG chunk.");
        }

        var length = BinaryPrimitives.ReadInt32BigEndian(remaining);
        if (length < 0 || length > remaining.Length - Framing)
        {
            throw new InvalidDataException("Invalid PNG chunk length.");
        }

        var type = BinaryPrimitives.ReadUInt32BigEndian(remaining[sizeof(uint)..]);
        var check = BinaryPrimitives.ReadUInt32BigEndian(remaining[(DataOffset + length)..]);
        if (check != CyclicRedundancyCheck32.Compute(remaining.Slice(sizeof(uint), sizeof(uint) + length), cancellationToken))
        {
            throw new InvalidDataException("Invalid PNG chunk checksum.");
        }

        var chunk = new PngChunk(type, position + DataOffset, length);
        position += length + Framing;
        return chunk;
    }

    /// <summary>Revisits a chunk whose framing and cyclic redundancy check have been checked.</summary>
    /// <param name="source">The validated PNG input.</param>
    /// <param name="position">The current chunk boundary, advanced past the chunk.</param>
    /// <param name="cancellationToken">Cancels the chunk traversal.</param>
    /// <returns>The chunk's position and type.</returns>
    internal static PngChunk ReadValidated(ReadOnlySpan<byte> source, ref int position, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var remainder = source[position..];
        var length = BinaryPrimitives.ReadInt32BigEndian(remainder);
        var type = BinaryPrimitives.ReadUInt32BigEndian(remainder[sizeof(uint)..]);
        var chunk = new PngChunk(type, position + DataOffset, length);
        position += length + Framing;
        return chunk;
    }

    /// <summary>Gets the data of a chunk.</summary>
    /// <param name="source">The encoded file.</param>
    /// <returns>The data without its framing.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> Data(ReadOnlySpan<byte> source) => source.Slice(Offset, Length);

    /// <summary>Finds the next IDAT in a sequence of consecutive, previously validated chunks.</summary>
    /// <param name="source">The validated PNG input.</param>
    /// <returns>The next chunk in the sequence.</returns>
    internal PngChunk NextImageData(ReadOnlySpan<byte> source)
    {
        var next = Offset + Length + sizeof(uint);
        return new(ImageData, next + DataOffset, BinaryPrimitives.ReadInt32BigEndian(source[next..]));
    }

    /// <summary>Checks the PNG chunk name alphabet without interpreting its reserved case bit.</summary>
    /// <param name="type">The four chunk name bytes.</param>
    /// <returns>Whether all bytes are ASCII letters.</returns>
    private static bool HasOnlyLetters(uint type)
    {
        for (var index = 0; index < sizeof(uint); index++)
        {
            if (((byte)((byte)type & ~LowercaseBit)) is < (byte)'A' or > (byte)'Z')
            {
                return false;
            }

            type >>= CharacterBits;
        }

        return true;
    }
}
