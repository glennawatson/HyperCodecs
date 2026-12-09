// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Pict.PictTestFile;

namespace HyperCodecs.Tests.Pict;

/// <summary>Describes one CopyBits operation and builds its bytes.</summary>
internal sealed record PictBitmapSpec
{
    /// <summary>The flag in the row bytes word that marks a PixMap.</summary>
    private const int PixelMapFlag = 0x8000;

    /// <summary>The operation code for direct-color bitmaps.</summary>
    private const int DirectCode = 0x9A;

    /// <summary>The operation code for direct-color bitmaps with a mask.</summary>
    private const int DirectMaskCode = 0x9B;

    /// <summary>The number of bytes of packSize, horizontal and vertical resolution.</summary>
    private const int ResolutionWords = 6;

    /// <summary>The number of bytes of plane bytes, color table handle and reserved long.</summary>
    private const int ReservedWords = 6;

    /// <summary>Gets the operation code.</summary>
    internal int OperationCode { get; init; } = 0x90;

    /// <summary>Gets a value indicating whether the bitmap is a PixMap.</summary>
    internal bool PixelMap { get; init; }

    /// <summary>Gets the row bytes without the PixMap flag.</summary>
    internal int RowBytes { get; init; }

    /// <summary>Gets the top, left, bottom and right edges of the source raster.</summary>
    internal int[] Bounds { get; init; } = [0, 0, 1, 1];

    /// <summary>Gets the source crop, or the bounds when null.</summary>
    internal int[]? Source { get; init; }

    /// <summary>Gets the destination rectangle, or the bounds when null.</summary>
    internal int[]? Target { get; init; }

    /// <summary>Gets the packing word of the PixMap.</summary>
    internal int PackType { get; init; }

    /// <summary>Gets the pixel type of the PixMap.</summary>
    internal int PixelType { get; init; }

    /// <summary>Gets the pixel size of the PixMap.</summary>
    internal int PixelSize { get; init; } = 1;

    /// <summary>Gets the component count of the PixMap.</summary>
    internal int Components { get; init; } = 1;

    /// <summary>Gets the component size of the PixMap.</summary>
    internal int ComponentSize { get; init; } = 1;

    /// <summary>Gets the flags word of the color table.</summary>
    internal int ColorTableFlags { get; init; }

    /// <summary>Gets the color table entries, each as value, red, green and blue.</summary>
    internal int[][] Palette { get; init; } = [];

    /// <summary>Gets the transfer mode.</summary>
    internal int Mode { get; init; }

    /// <summary>Gets the top, left, bottom and right edges of the mask region, used by odd operation codes.</summary>
    internal int[] Mask { get; init; } = [0, 0, 1, 1];

    /// <summary>Gets the bytes of the scan lines, including any length prefixes.</summary>
    internal byte[] Rows { get; init; } = [];

    /// <summary>Builds the operation, including the operation code.</summary>
    /// <returns>The version 2 operation.</returns>
    internal byte[] Build()
    {
        var direct = OperationCode is DirectCode or DirectMaskCode;
        List<byte> payload = [];
        if (direct)
        {
            payload.AddRange(new byte[sizeof(uint)]);
        }

        payload.AddRange(Words(RowBytes | (PixelMap ? PixelMapFlag : 0)));
        payload.AddRange(Words(Bounds));
        if (PixelMap)
        {
            WriteFormat(payload, direct);
        }

        payload.AddRange(Words(Source ?? Bounds));
        payload.AddRange(Words(Target ?? Bounds));
        payload.AddRange(Words(Mode));
        if ((OperationCode & 1) != 0)
        {
            payload.AddRange(Region(Mask));
        }

        payload.AddRange(Rows);
        return Operation(OperationCode, [.. payload]);
    }

    /// <summary>Writes the PixMap fields and, for indexed maps, the color table.</summary>
    /// <param name="payload">The bytes written so far.</param>
    /// <param name="direct">Whether the PixMap holds direct colors and has no color table.</param>
    private void WriteFormat(List<byte> payload, bool direct)
    {
        payload.AddRange(Words(0, PackType));
        payload.AddRange(new byte[ResolutionWords * sizeof(ushort)]);
        payload.AddRange(Words(PixelType, PixelSize, Components, ComponentSize));
        payload.AddRange(new byte[ReservedWords * sizeof(ushort)]);
        if (direct)
        {
            return;
        }

        payload.AddRange(Words(0, 0, ColorTableFlags, Palette.Length - 1));
        foreach (var entry in Palette)
        {
            payload.AddRange(Words(entry[0], entry[1] << 0x08, entry[0x02] << 0x08, entry[0x03] << 0x08));
        }
    }
}
