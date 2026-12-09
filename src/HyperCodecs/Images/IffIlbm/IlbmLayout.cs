// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.IffIlbm;

/// <summary>The properties and payload ranges for one ILBM raster.</summary>
/// <param name="Header">The bitmap header.</param>
/// <param name="ViewMode">The Amiga screen mode, or zero when absent.</param>
/// <param name="ColorMap">The range of palette triplets in the input.</param>
/// <param name="Body">The range of raster data in the input.</param>
internal readonly record struct IlbmLayout(IlbmHeader Header, uint ViewMode, Range ColorMap, Range Body)
{
    /// <summary>The CAMG bit for Extra Half-Bright mode.</summary>
    private const uint HalfBrightFlag = 0x80;

    /// <summary>The CAMG bit for Hold-And-Modify mode.</summary>
    private const uint HoldAndModifyFlag = 0x800;

    /// <summary>The shared bit depth for Extra Half-Bright and original-chipset Hold-And-Modify.</summary>
    private const int OriginalChipsetPlanes = 6;

    /// <summary>The AGA Hold-And-Modify depth.</summary>
    private const int Ham8Planes = 8;

    /// <summary>The largest accepted palette index width.</summary>
    private const int MaximumIndexedPlanes = 16;

    /// <summary>The depth of a deep, eight-bit-per-component ILBM.</summary>
    private const int RedGreenBluePlanes = 24;

    /// <summary>Resolves the color mode from the number of planes and the display flags.</summary>
    /// <returns>The interpretation of a complete pixel code.</returns>
    /// <exception cref="NotSupportedException">The display flags and plane count do not select a supported mode.</exception>
    internal IlbmColorMode GetColorMode()
    {
        var flags = ViewMode & (HoldAndModifyFlag | HalfBrightFlag);
        return flags switch
        {
            HoldAndModifyFlag when Header.ColorPlanes is OriginalChipsetPlanes or Ham8Planes => IlbmColorMode.HoldAndModify,
            HalfBrightFlag when Header.ColorPlanes == OriginalChipsetPlanes => IlbmColorMode.ExtraHalfBright,
            0 when Header.ColorPlanes == RedGreenBluePlanes => IlbmColorMode.RedGreenBlue,
            0 when Header.ColorPlanes is > 0 and <= MaximumIndexedPlanes => IlbmColorMode.Indexed,
            _ => throw new NotSupportedException("Unsupported ILBM color mode or bitplane count."),
        };
    }
}
