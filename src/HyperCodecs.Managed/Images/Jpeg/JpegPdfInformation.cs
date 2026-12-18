// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Describes the full-resolution byte planes of a PDF DCTDecode image.</summary>
/// <param name="Size">The image dimensions in samples.</param>
/// <param name="Components">The number of component planes.</param>
[DebuggerDisplay("{Size.Width} x {Size.Height}, {Components} planes")]
public readonly record struct JpegPdfInformation(ImageSize Size, int Components)
{
    /// <summary>Gets the number of bytes across all full-resolution planes.</summary>
    /// <exception cref="InvalidDataException">The sample count does not fit in a single span.</exception>
    public int ByteCount
    {
        get
        {
            if (Size.Width <= 0 || Size.Height <= 0 || Components <= 0 || Size.Width > int.MaxValue / Components / Size.Height)
            {
                throw new InvalidDataException("The JPEG sample planes do not fit in a single buffer.");
            }

            return Size.Width * Size.Height * Components;
        }
    }
}
