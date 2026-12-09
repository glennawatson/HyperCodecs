// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Netpbm;

/// <summary>Describes the first image in a Netpbm stream.</summary>
/// <param name="Size">The image dimensions.</param>
/// <param name="Depth">The number of stored samples per pixel.</param>
/// <param name="Maximum">The maximum value of each sample.</param>
/// <param name="Kind">The raster encoding.</param>
/// <param name="Tuple">The interpretation of a raw pixel.</param>
internal readonly record struct NetpbmLayout(ImageSize Size, int Depth, int Maximum, NetpbmRasterKind Kind, NetpbmTuple Tuple)
{
    /// <summary>The depth of a grayscale or monochrome pixel.</summary>
    internal const int GrayDepth = 1;

    /// <summary>The depth of a grayscale pixel with alpha.</summary>
    internal const int GrayAlphaDepth = sizeof(ushort);

    /// <summary>The depth of a truecolor pixel.</summary>
    internal const int RedGreenBlueDepth = ImageSize.PixelBytes - 1;

    /// <summary>The depth of a truecolor pixel with alpha.</summary>
    internal const int RedGreenBlueAlphaDepth = ImageSize.PixelBytes;
}
