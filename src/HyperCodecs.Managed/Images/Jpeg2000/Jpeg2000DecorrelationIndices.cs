// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The ordered input or output component indices of a collection.</summary>
internal readonly ref struct Jpeg2000DecorrelationIndices
{
    /// <summary>The serialized index values.</summary>
    private readonly ReadOnlySpan<byte> _bytes;

    /// <summary>The size in bytes of each index.</summary>
    private readonly int _width;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000DecorrelationIndices"/> struct.</summary>
    /// <param name="bytes">The serialized index values.</param>
    /// <param name="width">The size in bytes of each index.</param>
    internal Jpeg2000DecorrelationIndices(ReadOnlySpan<byte> bytes, int width)
    {
        _bytes = bytes;
        _width = width;
    }

    /// <summary>Gets the number of component indices.</summary>
    internal int Count => _bytes.Length / _width;

    /// <summary>Gets one component number in transform order.</summary>
    /// <param name="position">The position in the collection list.</param>
    /// <returns>The index in the full set of components.</returns>
    internal int Get(int position) => _width == 1 ? _bytes[position] : BinaryPrimitives.ReadUInt16BigEndian(_bytes[(position * _width)..]);
}
