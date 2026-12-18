// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dng;

/// <summary>The TIFF and DNG tags used to locate and read image data.</summary>
internal static class DngTags
{
    /// <summary>The directory's role in the file.</summary>
    internal const ushort NewSubfileType = 254;

    /// <summary>The stored column count.</summary>
    internal const ushort Width = 256;

    /// <summary>The stored row count.</summary>
    internal const ushort Height = 257;

    /// <summary>The precision of each sample.</summary>
    internal const ushort BitsPerSample = 258;

    /// <summary>The compression method.</summary>
    internal const ushort Compression = 259;

    /// <summary>The interpretation of the samples.</summary>
    internal const ushort Photometric = 262;

    /// <summary>The order of bits stored in a byte.</summary>
    internal const ushort FillOrder = 266;

    /// <summary>The stored strip locations.</summary>
    internal const ushort StripOffsets = 273;

    /// <summary>The display rotation and reflection.</summary>
    internal const ushort Orientation = 274;

    /// <summary>The sample count per pixel.</summary>
    internal const ushort SamplesPerPixel = 277;

    /// <summary>The number of rows in a full strip.</summary>
    internal const ushort RowsPerStrip = 278;

    /// <summary>The encoded strip lengths in bytes.</summary>
    internal const ushort StripByteCounts = 279;

    /// <summary>Whether the samples are interleaved or separate.</summary>
    internal const ushort PlanarConfiguration = 284;

    /// <summary>The full width of a tile.</summary>
    internal const ushort TileWidth = 322;

    /// <summary>The full height of a tile.</summary>
    internal const ushort TileHeight = 323;

    /// <summary>The stored tile locations.</summary>
    internal const ushort TileOffsets = 324;

    /// <summary>The encoded tile lengths in bytes.</summary>
    internal const ushort TileByteCounts = 325;

    /// <summary>Offsets of child image directories.</summary>
    internal const ushort SubImageFileDirectories = 330;

    /// <summary>The numeric representation of the samples.</summary>
    internal const ushort SampleFormat = 339;

    /// <summary>The optional JPEG tables stream for TIFF JPEG preview segments.</summary>
    internal const ushort JpegTables = 347;

    /// <summary>The repeating rows and columns of the color filter pattern.</summary>
    internal const ushort ColorFilterArrayRepeatPatternDimension = 33_421;

    /// <summary>The color plane indices in the repeating filter pattern.</summary>
    internal const ushort ColorFilterArrayPattern = 33_422;

    /// <summary>The writing specification version.</summary>
    internal const ushort Version = 50_706;

    /// <summary>The oldest reading specification version.</summary>
    internal const ushort BackwardVersion = 50_707;

    /// <summary>The non-localized camera name.</summary>
    internal const ushort UniqueCameraModel = 50_708;

    /// <summary>The TIFF-EP color code for each color plane.</summary>
    internal const ushort ColorFilterArrayPlaneColor = 50_710;

    /// <summary>The raw rows and columns without masked borders.</summary>
    internal const ushort ActiveArea = 50_829;
}
