// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The logical image metadata and physical sizes written into a FITS tile header.</summary>
/// <param name="Type">The original image BITPIX.</param>
/// <param name="Scaling">The original image calibration.</param>
/// <param name="Compression">The lossless tile algorithm.</param>
/// <param name="Rows">The number of tile descriptors in the table.</param>
/// <param name="HeapBytes">The compressed data size.</param>
/// <param name="TileHeight">The number of image rows in a complete tile.</param>
/// <param name="HCompressScale">The absolute HCOMPRESS quantization step.</param>
/// <param name="Quantization">The optional floating-point compression settings.</param>
internal readonly record struct FitsTileWriteInformation(
    FitsSampleType Type,
    FitsScaling Scaling,
    FitsTileCompression Compression,
    int Rows,
    int HeapBytes,
    int TileHeight,
    int HCompressScale,
    FitsQuantizedEncodingOptions? Quantization)
{
    /// <summary>Gets the two descriptors and two doubles in a quantized tile row.</summary>
    internal const int QuantizedRowBytes = (FitsTileColumn.ShortWidth + sizeof(double)) * sizeof(ushort);

    /// <summary>Gets the physical width of a binary-table row.</summary>
    internal int RowBytes => Quantization.HasValue ? QuantizedRowBytes : FitsTileColumn.ShortWidth;
}
