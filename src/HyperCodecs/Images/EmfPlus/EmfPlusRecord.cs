// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.EmfPlus;

/// <summary>An EMF+ record with its validated payload boundaries.</summary>
/// <param name="type">The MS-EMFPLUS type code.</param>
/// <param name="flags">The type-specific flags.</param>
/// <param name="data">The bounded record payload.</param>
internal readonly ref struct EmfPlusRecord(ushort type, ushort flags, ReadOnlySpan<byte> data)
{
    /// <summary>The fixed type, flags, size and data-size fields.</summary>
    private const int HeaderBytes = sizeof(ushort) + sizeof(ushort) + sizeof(uint) + sizeof(uint);

    /// <summary>The identifying high bits of an EMF+ graphics version.</summary>
    private const uint GraphicsSignature = 0xDBC01;

    /// <summary>Gets the MS-EMFPLUS type code.</summary>
    internal ushort Type { get; } = type;

    /// <summary>Gets the type-specific flags.</summary>
    internal ushort Flags { get; } = flags;

    /// <summary>Gets the bounded record payload.</summary>
    internal ReadOnlySpan<byte> Data { get; } = data;

    /// <summary>Consumes a complete record from an EMF+ comment payload.</summary>
    /// <param name="source">The unread records in the comment.</param>
    /// <returns>The complete record.</returns>
    /// <exception cref="InvalidDataException">The record header or length is invalid.</exception>
    internal static EmfPlusRecord Read(ref ReadOnlySpan<byte> source)
    {
        if (source.Length < HeaderBytes)
        {
            throw new InvalidDataException("The EMF+ record header is truncated.");
        }

        var type = BinaryPrimitives.ReadUInt16LittleEndian(source);
        var flags = BinaryPrimitives.ReadUInt16LittleEndian(source[sizeof(ushort)..]);
        var size = BinaryPrimitives.ReadUInt32LittleEndian(source[sizeof(uint)..]);
        var dataSize = BinaryPrimitives.ReadUInt32LittleEndian(source[(sizeof(uint) + sizeof(uint))..]);
        if (size < HeaderBytes || size > (uint)source.Length || size % sizeof(uint) != 0 || dataSize != size - HeaderBytes)
        {
            throw new InvalidDataException("The EMF+ record size is invalid.");
        }

        var data = source[HeaderBytes..(int)size];
        source = source[(int)size..];
        return new(type, flags, data);
    }

    /// <summary>Validates the signature and supported version number.</summary>
    /// <param name="version">The packed graphics version.</param>
    /// <exception cref="InvalidDataException">The graphics signature is invalid.</exception>
    /// <exception cref="NotSupportedException">The graphics version is a vendor extension.</exception>
    internal static void ValidateVersion(uint version)
    {
        const int versionBits = 12;
        const uint versionMask = (1U << versionBits) - 1U;
        const uint versionOne = 1;
        const uint versionOnePointOne = 2;
        if (version >> versionBits != GraphicsSignature)
        {
            throw new InvalidDataException("The EMF+ graphics signature is invalid.");
        }

        if ((version & versionMask) is not (versionOne or versionOnePointOne))
        {
            throw new NotSupportedException("The EMF+ graphics version is not supported.");
        }
    }

    /// <summary>Validates the expected size of a fixed-length payload.</summary>
    /// <param name="length">The exact required payload length.</param>
    /// <exception cref="InvalidDataException">The record payload has the wrong size.</exception>
    internal void RequireSize(int length)
    {
        if (Data.Length != length)
        {
            throw new InvalidDataException("The EMF+ record payload has the wrong size.");
        }
    }
}
