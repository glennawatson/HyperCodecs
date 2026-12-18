// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The visible and coded dimensions of a progressive 4:2:0 picture.</summary>
/// <param name="Width">The visible luma width.</param>
/// <param name="Height">The visible luma height.</param>
internal readonly record struct H264PulseCodeModulationGeometry(int Width, int Height)
{
    /// <summary>The horizontal and vertical cropping unit for 4:2:0 frame pictures (H.264 §7.4.2.1).</summary>
    internal const int CropUnit = 2;

    /// <summary>The maximum number of macroblocks in a Level 5.1 picture under H.264 Table A-1.</summary>
    internal const int MaxMacroblocks = 36_864;

    /// <summary>The maximum number of macroblocks in each dimension under H.264 Annex A.3.2 at Level 5.1.</summary>
    private const int MaxMacroblockSide = 543;

    /// <summary>Gets the row count in coded macroblocks.</summary>
    internal int Rows => (Height + H264Layout.MacroblockLuma - 1) / H264Layout.MacroblockLuma;

    /// <summary>Gets the column count in coded macroblocks.</summary>
    internal int Columns => (Width + H264Layout.MacroblockLuma - 1) / H264Layout.MacroblockLuma;

    /// <summary>Gets the crop to the right of the visible picture, in chroma samples.</summary>
    internal int RightCrop => ((Columns * H264Layout.MacroblockLuma) - Width) / CropUnit;

    /// <summary>Gets the crop below the visible picture, in chroma samples.</summary>
    internal int BottomCrop => ((Rows * H264Layout.MacroblockLuma) - Height) / CropUnit;

    /// <summary>Checks that the picture fits 4:2:0 cropping and the Level 5.1 macroblock budget.</summary>
    /// <param name="width">The visible luma width.</param>
    /// <param name="height">The visible luma height.</param>
    /// <returns>The validated dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is odd, too small or exceeds the Level 5.1 picture limits.</exception>
    internal static H264PulseCodeModulationGeometry Validate(int width, int height)
    {
        const int MaxSide = MaxMacroblockSide * H264Layout.MacroblockLuma;
        const int OddBit = CropUnit - 1;
        ArgumentOutOfRangeException.ThrowIfLessThan(width, CropUnit);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, CropUnit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, MaxSide);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, MaxSide);
        ArgumentOutOfRangeException.ThrowIfNotEqual(width & OddBit, 0, nameof(width));
        ArgumentOutOfRangeException.ThrowIfNotEqual(height & OddBit, 0, nameof(height));

        var size = new H264PulseCodeModulationGeometry(width, height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Columns * size.Rows, MaxMacroblocks, nameof(height));
        return size;
    }
}
