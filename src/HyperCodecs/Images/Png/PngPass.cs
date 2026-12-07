// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The pixel coordinates visited by a PNG pass.</summary>
/// <param name="X">The first column.</param>
/// <param name="Y">The first row.</param>
/// <param name="StepX">The horizontal distance between pixels.</param>
/// <param name="StepY">The vertical distance between rows.</param>
internal readonly record struct PngPass(int X, int Y, int StepX, int StepY)
{
    /// <summary>The pass for images stored in normal row order.</summary>
    private static readonly PngPass[] LinearPass = [new(0, 0, 1, 1)];

    /// <summary>The passes in the order defined by the Adam7 pattern.</summary>
    private static readonly PngPass[] Adam7Passes =
    [
        new(0, 0, 0x8, 0x8),
        new(0x4, 0, 0x8, 0x8),
        new(0, 0x4, 0x4, 0x8),
        new(0x2, 0, 0x4, 0x4),
        new(0, 0x2, 0x2, 0x4),
        new(1, 0, 0x2, 0x2),
        new(0, 1, 1, 0x2),
    ];

    /// <summary>Gets the scan order for the image.</summary>
    /// <param name="interlaced">Whether the image uses Adam7.</param>
    /// <returns>The passes in file order.</returns>
    internal static ReadOnlySpan<PngPass> ForImage(bool interlaced) => interlaced ? Adam7Passes : LinearPass;

    /// <summary>Gets the number of samples across the pass.</summary>
    /// <param name="width">The overall image width.</param>
    /// <returns>The pass width.</returns>
    internal int Width(int width) => width <= X ? 0 : ((width - X - 1) / StepX) + 1;

    /// <summary>Gets the number of scanlines in the pass.</summary>
    /// <param name="height">The overall image height.</param>
    /// <returns>The pass height.</returns>
    internal int Height(int height) => height <= Y ? 0 : ((height - Y - 1) / StepY) + 1;
}
