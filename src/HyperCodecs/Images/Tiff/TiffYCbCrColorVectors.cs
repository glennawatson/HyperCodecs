// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Broadcasts TIFF YCbCr conversion constants across four adjacent pixels.</summary>
/// <param name="LumaReference">The first reference luma code.</param>
/// <param name="BlueReference">The neutral Cb code.</param>
/// <param name="RedReference">The neutral Cr code.</param>
/// <param name="Red">The conversion weights for red pixels.</param>
/// <param name="Green">The conversion weights for green pixels.</param>
/// <param name="Blue">The conversion weights for blue pixels.</param>
internal readonly record struct TiffYCbCrColorVectors(
    Vector128<float> LumaReference,
    Vector128<float> BlueReference,
    Vector128<float> RedReference,
    TiffYCbCrColorVectorsChannelFactors Red,
    TiffYCbCrColorVectorsChannelFactors Green,
    TiffYCbCrColorVectorsChannelFactors Blue)
{
    /// <summary>The offset of blue in the RGB matrix.</summary>
    private const int BlueChannel = 2;

    /// <summary>The number of bits per output component.</summary>
    private const int ByteBits = 8;

    /// <summary>The bias used when rounding to the nearest byte.</summary>
    private const float Half = 0.5F;

    /// <summary>Creates the vector conversion constants for the selected page.</summary>
    /// <param name="matrix">The TIFF conversion matrix.</param>
    /// <returns>The lane-wise conversion state.</returns>
    internal static TiffYCbCrColorVectors Create(in TiffYCbCrMatrix matrix) =>
        new(
            Vector128.Create(matrix.YBlack),
            Vector128.Create(matrix.CbBlack),
            Vector128.Create(matrix.CrBlack),
            new(Vector128.Create(matrix.Y[0]), Vector128<float>.Zero, Vector128.Create(matrix.Cr[0])),
            new(Vector128.Create(matrix.Y[1]), Vector128.Create(matrix.Cb[1]), Vector128.Create(matrix.Cr[1])),
            new(Vector128.Create(matrix.Y[BlueChannel]), Vector128.Create(matrix.Cb[BlueChannel]), Vector128<float>.Zero));

    /// <summary>Converts four sample triples to four little-endian RGBA pixels.</summary>
    /// <param name="colors">The reference offsets and output weights.</param>
    /// <param name="luma">One luma per lane.</param>
    /// <param name="cb">Blue chroma for each pixel.</param>
    /// <param name="cr">Red chroma for each pixel.</param>
    /// <returns>Opaque RGBA bytes.</returns>
    internal static Vector128<byte> Pack(in TiffYCbCrColorVectors colors, Vector128<float> luma, Vector128<float> cb, Vector128<float> cr)
    {
        var y = luma - colors.LumaReference;
        cb -= colors.BlueReference;
        cr -= colors.RedReference;
        var red = ConvertChannel(colors.Red, y, cb, cr);
        var green = ConvertChannel(colors.Green, y, cb, cr);
        var blue = ConvertChannel(colors.Blue, y, cb, cr);
        var alpha = Vector128.Create((uint)byte.MaxValue << (ByteBits * TiffRgb8.Components));
        return (red | (green << ByteBits) | (blue << (ByteBits * BlueChannel)) | alpha).AsByte();
    }

    /// <summary>Applies all three input weights to the same RGB channel in four pixels.</summary>
    /// <param name="factors">The luma and chroma weights for one output channel.</param>
    /// <param name="y">Reference-adjusted luma.</param>
    /// <param name="cb">Reference-adjusted blue chroma.</param>
    /// <param name="cr">Reference-adjusted red chroma.</param>
    /// <returns>The rounded and clipped channel bytes in separate lanes.</returns>
    private static Vector128<uint> ConvertChannel(in TiffYCbCrColorVectorsChannelFactors factors, Vector128<float> y, Vector128<float> cb, Vector128<float> cr)
    {
        var value = (factors.Y * y) + (factors.Cb * cb) + (factors.Cr * cr);
        var clipped = Vector128.Clamp(value + Vector128.Create(Half), Vector128<float>.Zero, Vector128.Create((float)byte.MaxValue));
        return Vector128.ConvertToInt32Native(clipped).AsUInt32();
    }
}
