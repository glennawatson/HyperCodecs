// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Images.Dng;

/// <summary>The checked bytes of a directory field.</summary>
/// <param name="type">The TIFF field type.</param>
/// <param name="count">The number of encoded elements.</param>
/// <param name="data">The bytes of the elements.</param>
/// <param name="header">The TIFF file's field layout and byte order.</param>
internal readonly ref struct DngField(TiffFieldType type, int count, ReadOnlySpan<byte> data, TiffDirectoryHeader header)
{
    /// <summary>Gets the TIFF field type.</summary>
    internal TiffFieldType Type => type;

    /// <summary>Gets the number of elements, or zero for an absent field.</summary>
    internal int Count => count;

    /// <summary>Gets the original field data without endian conversion.</summary>
    internal ReadOnlySpan<byte> Data { get; } = data;

    /// <summary>Reads a checked unsigned integer element.</summary>
    /// <param name="index">The zero-based element index in the TIFF field.</param>
    /// <returns>The element's value in host order.</returns>
    /// <exception cref="InvalidDataException">The index or field type cannot address an unsigned element.</exception>
    internal ulong ReadUnsigned(int index)
    {
        if ((uint)index >= (uint)count)
        {
            throw new InvalidDataException("A Digital Negative field has too few elements.");
        }

        return TiffDirectoryReader.ReadUnsigned(Data[(index * TiffDirectoryReader.ElementSize(type))..], header, type);
    }
}
