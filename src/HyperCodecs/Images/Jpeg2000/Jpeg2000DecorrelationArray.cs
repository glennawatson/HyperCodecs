// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A borrowed, shape-checked array of component transform coefficients.</summary>
internal readonly ref struct Jpeg2000DecorrelationArray
{
    /// <summary>The serialized coefficients in matrix row order.</summary>
    private readonly ReadOnlySpan<byte> _data;

    /// <summary>The number of bytes per coefficient.</summary>
    private readonly int _width;

    /// <summary>The coefficient representation from Imct.</summary>
    private readonly int _format;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000DecorrelationArray"/> struct.</summary>
    /// <param name="data">The serialized coefficients in matrix row order.</param>
    /// <param name="width">The number of bytes per coefficient.</param>
    /// <param name="format">The coefficient representation from Imct.</param>
    internal Jpeg2000DecorrelationArray(ReadOnlySpan<byte> data, int width, int format)
    {
        _data = data;
        _width = width;
        _format = format;
    }

    /// <summary>Gets whether the transform uses no explicit array.</summary>
    internal bool IsEmpty => _data.IsEmpty;

    /// <summary>Reads the finite coefficient at the validated array offset.</summary>
    /// <param name="index">The zero-based coefficient index.</param>
    /// <returns>The decoded coefficient.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal double Get(int index) => Jpeg2000DecorrelationArrays.ReadElement(_data[(index * _width)..], _format);
}
