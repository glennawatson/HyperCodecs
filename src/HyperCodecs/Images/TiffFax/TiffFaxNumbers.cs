// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.TiffFax;

/// <summary>A validated span of SHORT or LONG values in file order.</summary>
internal readonly ref struct TiffFaxNumbers
{
    /// <summary>The byte order of the values.</summary>
    private readonly TiffFaxInput _input;

    /// <summary>The encoded values.</summary>
    private readonly ReadOnlySpan<byte> _values;

    /// <summary>The byte count of one encoded value.</summary>
    private readonly int _elementLength;

    /// <summary>Initializes a new instance of the <see cref="TiffFaxNumbers"/> struct.</summary>
    /// <param name="input">The file containing the values.</param>
    /// <param name="values">The validated byte range of the array.</param>
    /// <param name="elementLength">The byte count of one value.</param>
    internal TiffFaxNumbers(TiffFaxInput input, ReadOnlySpan<byte> values, int elementLength)
    {
        _input = input;
        _values = values;
        _elementLength = elementLength;
    }

    /// <summary>Returns one value at a zero-based index within the validated array.</summary>
    /// <param name="index">The zero-based element index.</param>
    /// <returns>The value in native byte order.</returns>
    internal uint At(int index)
    {
        var value = _values[(index * _elementLength)..];
        return _elementLength == sizeof(ushort) ? _input.ReadShort(value) : _input.ReadLong(value);
    }
}
