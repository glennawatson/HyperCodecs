// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.TiffFax;

/// <summary>Reads classic TIFF values in the file's byte order.</summary>
internal readonly ref struct TiffFaxInput
{
    /// <summary>The first byte that can belong to a directory.</summary>
    internal const int HeaderLength = 8;

    /// <summary>The TIFF magic number, independent of byte order.</summary>
    private const ushort Magic = 42;

    /// <summary>The header offset of the first directory pointer.</summary>
    private const int FirstDirectoryPosition = 4;

    /// <summary>The complete file for resolving absolute offsets.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>Initializes a new instance of the <see cref="TiffFaxInput"/> struct.</summary>
    /// <param name="source">The complete file.</param>
    /// <exception cref="InvalidDataException">The file has no classic TIFF header.</exception>
    internal TiffFaxInput(ReadOnlySpan<byte> source)
    {
        _source = source;
        if (source.Length < HeaderLength)
        {
            throw new InvalidDataException("Truncated TIFF-FX header.");
        }

        IsLittleEndian = source[..sizeof(ushort)].SequenceEqual("II"u8);
        if ((!IsLittleEndian && !source[..sizeof(ushort)].SequenceEqual("MM"u8)) || ReadShort(source[sizeof(ushort)..]) != Magic)
        {
            throw new InvalidDataException("TIFF-FX requires a classic TIFF header.");
        }
    }

    /// <summary>Gets a value indicating whether the file stores TIFF fields in little-endian order.</summary>
    internal bool IsLittleEndian { get; }

    /// <summary>Gets the byte offset of the first image directory.</summary>
    internal uint FirstDirectory => ReadLong(_source[FirstDirectoryPosition..]);

    /// <summary>Reads an unsigned 16-bit field value.</summary>
    /// <param name="value">At least two bytes in file order.</param>
    /// <returns>The native-endian value.</returns>
    internal ushort ReadShort(ReadOnlySpan<byte> value) => IsLittleEndian
        ? BinaryPrimitives.ReadUInt16LittleEndian(value)
        : BinaryPrimitives.ReadUInt16BigEndian(value);

    /// <summary>Reads an unsigned 32-bit field value.</summary>
    /// <param name="value">At least four bytes in file order.</param>
    /// <returns>The native-endian value.</returns>
    internal uint ReadLong(ReadOnlySpan<byte> value) => IsLittleEndian
        ? BinaryPrimitives.ReadUInt32LittleEndian(value)
        : BinaryPrimitives.ReadUInt32BigEndian(value);

    /// <summary>Resolves a file offset and length without accepting a range in the header.</summary>
    /// <param name="offset">The absolute file offset.</param>
    /// <param name="length">The required byte count.</param>
    /// <returns>The requested file range.</returns>
    /// <exception cref="InvalidDataException">The requested byte range is outside the file.</exception>
    internal ReadOnlySpan<byte> ReadRange(uint offset, ulong length)
    {
        if (offset < HeaderLength || length > (ulong)_source.Length || offset + length > (ulong)_source.Length)
        {
            throw new InvalidDataException("A TIFF-FX offset or length is outside the file.");
        }

        return _source.Slice((int)offset, (int)length);
    }
}
