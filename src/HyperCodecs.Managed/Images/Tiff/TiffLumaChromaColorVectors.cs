// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Broadcasts TIFF luma-chroma conversion constants across four adjacent pixels.</summary>
/// <param name="LumaReference">The first reference luma code.</param>
/// <param name="BlueReference">The neutral blue chroma code.</param>
/// <param name="RedReference">The neutral red chroma code.</param>
/// <param name="Red">The conversion weights for red pixels.</param>
/// <param name="Green">The conversion weights for green pixels.</param>
/// <param name="Blue">The conversion weights for blue pixels.</param>
internal readonly record struct TiffLumaChromaColorVectors(
    Vector128<float> LumaReference,
    Vector128<float> BlueReference,
    Vector128<float> RedReference,
    TiffLumaChromaColorVectorsChannelFactors Red,
    TiffLumaChromaColorVectorsChannelFactors Green,
    TiffLumaChromaColorVectorsChannelFactors Blue)
{
    /// <summary>The offset of blue in the red-green-blue matrix.</summary>
    private const int BlueChannel = 2;

    /// <summary>The number of bits per output component.</summary>
    private const int ByteBits = 8;

    /// <summary>The bias used when rounding to the nearest byte.</summary>
    private const float Half = 0.5F;

    /// <summary>Creates the vector conversion constants for the selected page.</summary>
    /// <param name="matrix">The TIFF conversion matrix.</param>
    /// <returns>The lane-wise conversion state.</returns>
    internal static TiffLumaChromaColorVectors Create(in TiffLumaChromaMatrix matrix) =>
        new(
            Vector128.Create(matrix.YBlack),
            Vector128.Create(matrix.ChromaBlueBlack),
            Vector128.Create(matrix.ChromaRedBlack),
            new(Vector128.Create(matrix.Y[0]), Vector128<float>.Zero, Vector128.Create(matrix.ChromaRed[0])),
            new(Vector128.Create(matrix.Y[1]), Vector128.Create(matrix.ChromaBlue[1]), Vector128.Create(matrix.ChromaRed[1])),
            new(Vector128.Create(matrix.Y[BlueChannel]), Vector128.Create(matrix.ChromaBlue[BlueChannel]), Vector128<float>.Zero));

    /// <summary>Converts four sample triples to four little-endian red-green-blue-alpha pixels.</summary>
    /// <param name="colors">The reference offsets and output weights.</param>
    /// <param name="luma">One luma per lane.</param>
    /// <param name="chromaBlue">Blue chroma for each pixel.</param>
    /// <param name="chromaRed">Red chroma for each pixel.</param>
    /// <returns>Opaque red-green-blue-alpha bytes.</returns>
    internal static Vector128<byte> Pack(in TiffLumaChromaColorVectors colors, Vector128<float> luma, Vector128<float> chromaBlue, Vector128<float> chromaRed)
    {
        var y = luma - colors.LumaReference;
        chromaBlue -= colors.BlueReference;
        chromaRed -= colors.RedReference;
        var red = ConvertChannel(colors.Red, y, chromaBlue, chromaRed);
        var green = ConvertChannel(colors.Green, y, chromaBlue, chromaRed);
        var blue = ConvertChannel(colors.Blue, y, chromaBlue, chromaRed);
        var alpha = Vector128.Create((uint)byte.MaxValue << (ByteBits * TiffRedGreenBlue8.Components));
        return (red | (green << ByteBits) | (blue << (ByteBits * BlueChannel)) | alpha).AsByte();
    }

    /// <summary>Applies all three input weights to the same red-green-blue channel in four pixels.</summary>
    /// <param name="factors">The luma and chroma weights for one output channel.</param>
    /// <param name="y">Reference-adjusted luma.</param>
    /// <param name="chromaBlue">Reference-adjusted blue chroma.</param>
    /// <param name="chromaRed">Reference-adjusted red chroma.</param>
    /// <returns>The rounded and clipped channel bytes in separate lanes.</returns>
    private static Vector128<uint> ConvertChannel(in TiffLumaChromaColorVectorsChannelFactors factors, Vector128<float> y, Vector128<float> chromaBlue, Vector128<float> chromaRed)
    {
        var value = (factors.Y * y) + (factors.ChromaBlue * chromaBlue) + (factors.ChromaRed * chromaRed);
        var clipped = Vector128.Clamp(value + Vector128.Create(Half), Vector128<float>.Zero, Vector128.Create((float)byte.MaxValue));
        return Vector128.ConvertToInt32Native(clipped).AsUInt32();
    }
}
