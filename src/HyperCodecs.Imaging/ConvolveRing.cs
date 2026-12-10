// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The source rows a convolution reads, one slot per kernel row, each padded with repeated edge pixels.</summary>
/// <param name="Slots">The rows, one after another.</param>
/// <param name="RowFloats">The floats in a padded row.</param>
/// <param name="Kernel">The kernel.</param>
/// <param name="Straight">A row of straight bytes when only colour is convolved, otherwise empty.</param>
[DebuggerDisplay("ConvolveRing Slots {Slots}, RowFloats {RowFloats}, Kernel {Kernel}, Straight {Straight}")]
internal readonly record struct ConvolveRing(float[] Slots, int RowFloats, ImageKernel Kernel, byte[] Straight)
{
    /// <summary>Gets the slot holding a source row.</summary>
    /// <param name="row">The source row, which may be outside the image.</param>
    /// <returns>The slot's floats.</returns>
    internal Span<float> Slot(int row)
    {
        var slot = ((row % Kernel.Height) + Kernel.Height) % Kernel.Height;
        return Slots.AsSpan(slot * RowFloats, RowFloats);
    }
}
