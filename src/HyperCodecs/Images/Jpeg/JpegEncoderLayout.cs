// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Describes the packing and alpha treatment of a JPEG source raster.</summary>
/// <param name="BytesPerPixel">The number of source bytes per pixel.</param>
/// <param name="WhiteMatte">Whether to treat the pixels as straight BGRA and composite them over white.</param>
internal readonly record struct JpegEncoderLayout(int BytesPerPixel, bool WhiteMatte)
{
    /// <summary>The number of bytes in a packed RGB triple.</summary>
    internal const int RedGreenBlue24Bytes = 3;

    /// <summary>Gets the single-byte grayscale layout.</summary>
    internal static JpegEncoderLayout Gray => new(1, false);

    /// <summary>Gets the three-byte, opaque RGB layout.</summary>
    internal static JpegEncoderLayout RedGreenBlue24 => new(RedGreenBlue24Bytes, false);

    /// <summary>Gets the four-byte RGB layout with an unused fourth byte.</summary>
    internal static JpegEncoderLayout RedGreenBlueUnused32 => new(ImageSize.PixelBytes, false);

    /// <summary>Gets the four-byte straight BGRA layout composited over white.</summary>
    internal static JpegEncoderLayout BlueGreenRedAlpha32 => new(ImageSize.PixelBytes, true);
}
