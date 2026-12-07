// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.IffIlbm;

/// <summary>Combines one bit from every plane into the corresponding pixel code.</summary>
internal static class IlbmPlaneCodes
{
    /// <summary>The largest plane count whose codes fit in the vector lanes.</summary>
    internal const int VectorPlaneLimit = sizeof(ushort) * IlbmHeader.BitsPerByte;

    /// <summary>The eight pixel masks in an on-disk plane byte, from left to right.</summary>
    private static readonly Vector128<ushort> PixelMasks = Vector128.Create((ushort)0x80, 0x40, 0x20, 0x10, 0x08, 0x04, 0x02, 0x01);

    /// <summary>Transposes one byte from each plane into eight adjacent pixel codes.</summary>
    /// <param name="planes">The plane rows starting at the first byte of the block.</param>
    /// <param name="planeBytes">The stride between corresponding bytes in consecutive planes.</param>
    /// <returns>Eight adjacent pixel codes.</returns>
    internal static Vector128<ushort> ReadBlock(ReadOnlySpan<byte> planes, int planeBytes)
    {
        var codes = Vector128<ushort>.Zero;
        ushort weight = 1;
        for (var offset = 0; offset < planes.Length; offset += planeBytes)
        {
            var bits = Vector128.Create((ushort)planes[offset]) & PixelMasks;
            codes |= Vector128.Equals(bits, PixelMasks) & Vector128.Create(weight);
            weight <<= 1;
        }

        return codes;
    }

    /// <summary>Reads one pixel code, including deep RGB codes and narrowed final bytes of a row.</summary>
    /// <param name="planes">The plane rows starting at the first byte for this pixel.</param>
    /// <param name="planeBytes">The stride between corresponding bytes in consecutive planes.</param>
    /// <param name="shift">The bit offset of the pixel in the plane byte.</param>
    /// <returns>The assembled code.</returns>
    internal static int ReadPixel(ReadOnlySpan<byte> planes, int planeBytes, int shift)
    {
        var code = 0;
        var weight = 1;
        for (var offset = 0; offset < planes.Length; offset += planeBytes)
        {
            code |= ((planes[offset] >> shift) & 1) * weight;
            weight <<= 1;
        }

        return code;
    }
}
