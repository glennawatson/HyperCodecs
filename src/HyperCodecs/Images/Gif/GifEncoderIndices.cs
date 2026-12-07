// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Gif;

/// <summary>Reads indices from either a pre-indexed raster or an exact RGBA palette mapping.</summary>
internal readonly ref struct GifEncoderIndices
{
    /// <summary>The packed source indices or RGBA pixels.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>Canonical colours for an RGBA raster, or empty for direct indices.</summary>
    private readonly ReadOnlySpan<uint> _colours;

    /// <summary>The lookup slots for an RGBA raster.</summary>
    private readonly ReadOnlySpan<ushort> _slots;

    /// <summary>Initializes a new instance of the <see cref="GifEncoderIndices"/> struct for direct indices.</summary>
    /// <param name="indices">One colour index per pixel.</param>
    internal GifEncoderIndices(ReadOnlySpan<byte> indices) => _source = indices;

    /// <summary>Initializes a new instance of the <see cref="GifEncoderIndices"/> struct for RGBA.</summary>
    /// <param name="pixels">The packed straight-alpha RGBA8 raster.</param>
    /// <param name="colours">The indexed colours in the raster.</param>
    /// <param name="slots">The hash lookup for the colours.</param>
    internal GifEncoderIndices(ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> colours, ReadOnlySpan<ushort> slots)
    {
        _source = pixels;
        _colours = colours;
        _slots = slots;
    }

    /// <summary>Reads a pixel's colour index.</summary>
    /// <param name="index">The row-major pixel position.</param>
    /// <returns>The palette index for this pixel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte Read(int index) => _colours.IsEmpty
        ? _source[index]
        : GifEncoderPalette.GetIndex(BinaryPrimitives.ReadUInt32LittleEndian(_source[(index * ImageSize.PixelBytes)..]), _colours, _slots);
}
