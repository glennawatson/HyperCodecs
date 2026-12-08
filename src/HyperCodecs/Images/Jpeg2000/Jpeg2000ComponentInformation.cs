// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Describes the shared grid of native JPEG 2000 component planes.</summary>
/// <param name="Size">The dimensions of each component plane.</param>
/// <param name="Components">The number of component planes.</param>
[DebuggerDisplay("{Size.Width} x {Size.Height}, {Components} planes")]
public readonly record struct Jpeg2000ComponentInformation(ImageSize Size, int Components)
{
    /// <summary>Gets the number of signed integer slots needed for all the native samples.</summary>
    /// <exception cref="InvalidDataException">The planes do not fit in one buffer.</exception>
    public int SampleCount
    {
        get
        {
            if (Size.Width <= 0 || Size.Height <= 0 || Components <= 0 || Size.Width > int.MaxValue / sizeof(int) / Components / Size.Height)
            {
                throw new InvalidDataException("The JPEG 2000 component planes do not fit in a single buffer.");
            }

            return Size.Width * Size.Height * Components;
        }
    }
}
