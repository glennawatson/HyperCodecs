// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>A bounded TIFF field containing unsigned integral data.</summary>
/// <param name="data">The encoded values of the field.</param>
/// <param name="type">The type of the encoded values.</param>
/// <param name="width">The width of one value in bytes.</param>
/// <param name="header">The byte order of the field.</param>
internal readonly ref struct TiffIntegerField(ReadOnlySpan<byte> data, TiffFieldType type, int width, TiffDirectoryHeader header)
{
    /// <summary>The encoded values, stored in file byte order.</summary>
    private readonly ReadOnlySpan<byte> _data = data;

    /// <summary>Gets the number of values, or zero for an absent field.</summary>
    internal int Count => _data.IsEmpty ? 0 : _data.Length / width;

    /// <summary>Reads a checked value, including BigTIFF 64-bit offsets.</summary>
    /// <param name="index">The zero-based field element.</param>
    /// <returns>The value widened to 64 bits.</returns>
    /// <exception cref="InvalidDataException">The index is outside the stored field.</exception>
    internal ulong Get(int index)
    {
        if ((uint)index >= (uint)Count)
        {
            throw new InvalidDataException("A required TIFF field value is missing.");
        }

        return TiffDirectoryReader.ReadUnsigned(_data[(index * width)..], header, type);
    }
}
