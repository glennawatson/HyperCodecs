// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Radiance;

/// <summary>Maps the file's scanline order to top-down rows and left-to-right columns.</summary>
/// <param name="Major">The axis that changes between scanlines.</param>
/// <param name="Minor">The axis that changes within a scanline.</param>
internal readonly record struct RadianceLayout(RadianceAxis Major, RadianceAxis Minor)
{
    /// <summary>Gets the dimensions in pixels.</summary>
    internal ImageSize Size => Major.IsHorizontal ? new(Major.Length, Minor.Length) : new(Minor.Length, Major.Length);

    /// <summary>Gets the number of stored scanlines.</summary>
    internal int ScanlineCount => Major.Length;

    /// <summary>Gets the number of pixels in each stored scanline.</summary>
    internal int ScanlineLength => Minor.Length;

    /// <summary>Computes the destination pixel offset and stride of a stored scanline.</summary>
    /// <param name="line">The scanline number in the encoded file.</param>
    /// <returns>The scanline's placement in the output.</returns>
    internal RadianceOutputScanline GetScanline(int line)
    {
        var width = Size.Width;
        var major = Major.Reversed ? Major.Length - 1 - line : line;
        var minor = Minor.Reversed ? Minor.Length - 1 : 0;
        var offset = Major.IsHorizontal ? (minor * width) + major : (major * width) + minor;
        var stride = Major.IsHorizontal ? width : 1;
        return new(offset, Minor.Reversed ? -stride : stride, Minor.Length);
    }
}
