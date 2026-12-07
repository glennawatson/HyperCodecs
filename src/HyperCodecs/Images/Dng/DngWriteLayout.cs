// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Images.Dng;

/// <summary>Computes classic TIFF file offsets before a DNG writer emits any bytes.</summary>
/// <param name="Strips">The raw strip geometry.</param>
/// <param name="Channels">The number of samples per pixel.</param>
/// <param name="CameraBytes">The camera identifier length including its trailing null.</param>
internal readonly record struct DngWriteLayout(DngWriteStrips Strips, ushort Channels, int CameraBytes)
{
    /// <summary>The length of a TIFF rational value.</summary>
    internal const int RationalBytes = sizeof(uint) + sizeof(uint);

    /// <summary>The number of entries in a three-by-three XYZ-to-camera matrix.</summary>
    internal const int ColorMatrixCount = 9;

    /// <summary>The number of fixed fields present in every encoded DNG.</summary>
    private const ushort CommonEntries = 22;

    /// <summary>The additional tags that describe a Bayer color filter array.</summary>
    private const ushort BayerEntries = 3;

    /// <summary>Gets whether the image has a Bayer color filter array.</summary>
    internal bool IsBayer => Channels == 1;

    /// <summary>Gets the number of fields in the raw directory.</summary>
    internal ushort EntryCount => (ushort)(CommonEntries + (IsBayer ? BayerEntries : 0));

    /// <summary>Gets the start of the first out-of-line sample-depth array.</summary>
    internal int BitsOffset => TiffDirectoryReader.ClassicHeaderSize + sizeof(ushort) + (EntryCount * ClassicTiffFields.EntryBytes) + sizeof(uint);

    /// <summary>Gets the start of the out-of-line black levels.</summary>
    internal int BlackOffset => BitsOffset + ChannelFieldBytes;

    /// <summary>Gets the start of the out-of-line white levels.</summary>
    internal int WhiteOffset => BlackOffset + ChannelFieldBytes;

    /// <summary>Gets the start of the horizontal resolution fraction.</summary>
    internal int XResolutionOffset => WhiteOffset + ChannelFieldBytes;

    /// <summary>Gets the start of the vertical resolution fraction.</summary>
    internal int YResolutionOffset => XResolutionOffset + RationalBytes;

    /// <summary>Gets the start of the nine signed color matrix fractions.</summary>
    internal int MatrixOffset => YResolutionOffset + RationalBytes;

    /// <summary>Gets the initial header, directory and fixed out-of-line values length.</summary>
    internal int PrefixBytes => MatrixOffset + (ColorMatrixCount * RationalBytes);

    /// <summary>Gets whether the camera name fits in its directory entry.</summary>
    internal bool HasInlineCamera => CameraBytes <= sizeof(uint);

    /// <summary>Gets the start of the out-of-line StripOffsets table, if present.</summary>
    internal long StripOffsets => PrefixBytes + CameraFieldBytes;

    /// <summary>Gets the start of the out-of-line StripByteCounts table, if present.</summary>
    internal long StripLengths => StripOffsets + Strips.TableBytes;

    /// <summary>Gets the start of the first raw strip.</summary>
    internal long PixelOffset => StripLengths + Strips.TableBytes;

    /// <summary>Gets the length of an out-of-line per-channel SHORT field.</summary>
    private int ChannelFieldBytes => IsBayer ? 0 : Channels * sizeof(ushort);

    /// <summary>Gets the padded byte count of an out-of-line camera name.</summary>
    private long CameraFieldBytes => HasInlineCamera ? 0 : (long)CameraBytes + (CameraBytes & 1);
}
