// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A straight (not premultiplied) colour with alpha.</summary>
/// <param name="Red">The red intensity.</param>
/// <param name="Green">The green intensity.</param>
/// <param name="Blue">The blue intensity.</param>
/// <param name="Alpha">The opacity, from 0 (clear) to 255 (opaque).</param>
[DebuggerDisplay("ImageColor #{Red:X2}{Green:X2}{Blue:X2}{Alpha:X2}")]
public readonly record struct ImageColor(byte Red, byte Green, byte Blue, byte Alpha)
{
    /// <summary>The bits in a byte.</summary>
    private const int ByteShift = 8;

    /// <summary>The shift of blue in a packed pixel.</summary>
    private const int BlueShift = ByteShift * 2;

    /// <summary>The shift of alpha in a packed pixel.</summary>
    private const int AlphaShift = ByteShift * 3;

    /// <summary>Gets the premultiplied pixel as it sits in a frame, read as a little-endian 32-bit word.</summary>
    internal uint PremultipliedWord
    {
        get
        {
            var word = (uint)ByteScale.DivideBy255(Red * Alpha)
                | ((uint)ByteScale.DivideBy255(Green * Alpha) << ByteShift)
                | ((uint)ByteScale.DivideBy255(Blue * Alpha) << BlueShift)
                | ((uint)Alpha << AlphaShift);
            return BitConverter.IsLittleEndian ? word : BinaryPrimitives.ReverseEndianness(word);
        }
    }
}
