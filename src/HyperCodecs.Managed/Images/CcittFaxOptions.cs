// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Describes one independently coded CCITT fax block.</summary>
/// <param name="Size">The number of columns and rows supplied by the enclosing format.</param>
/// <param name="Compression">The coding and scan-line framing.</param>
/// <param name="LeastSignificantBitFirst">Whether the input bytes use reversed bit order, as in TIFF FillOrder 2.</param>
[DebuggerDisplay("{Size.Width} x {Size.Height}: {Compression}")]
public readonly record struct CcittFaxOptions(ImageSize Size, CcittFaxCompression Compression, bool LeastSignificantBitFirst)
{
    /// <summary>Gets the number of bytes in the packed, byte-aligned output.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions are not positive or the image does not fit in one span.</exception>
    public int PackedByteCount
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Size.Width);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Size.Height);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(RowBytes, int.MaxValue / Size.Height);
            return RowBytes * Size.Height;
        }
    }

    /// <summary>Gets the minimum stride of one output row.</summary>
    internal int RowBytes => ImageSize.BilevelRowBytes(Size.Width);
}
