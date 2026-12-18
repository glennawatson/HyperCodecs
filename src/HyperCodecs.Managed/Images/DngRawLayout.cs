// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Describes the stored sensor samples, before raw processing or orientation.</summary>
/// <param name="Size">The stored columns and rows, including masked pixels.</param>
/// <param name="SamplesPerPixel">The number of interleaved samples per pixel.</param>
/// <param name="BitsPerSample">The encoded precision of each sample.</param>
/// <param name="IsFloatingPoint">Whether the samples are IEEE floating point.</param>
/// <param name="IsColorFilterArray">Whether the samples form a color filter array.</param>
/// <param name="ActiveLeft">The left edge of the active image in stored pixels.</param>
/// <param name="ActiveTop">The top edge of the active image in stored pixels.</param>
/// <param name="ActiveSize">The active image dimensions, without masked borders.</param>
[DebuggerDisplay("{Size.Width} x {Size.Height}, {SamplesPerPixel} samples/pixel, {BitsPerSample} bits/sample")]
public readonly record struct DngRawLayout(
    ImageSize Size,
    int SamplesPerPixel,
    int BitsPerSample,
    bool IsFloatingPoint,
    bool IsColorFilterArray,
    int ActiveLeft,
    int ActiveTop,
    ImageSize ActiveSize)
{
    /// <summary>Gets the number of elements needed to store the raw samples.</summary>
    /// <exception cref="InvalidDataException">The dimensions and sample count do not fit a managed span.</exception>
    public int SampleCount
    {
        get
        {
            if (SamplesPerPixel <= 0 || Size.Width <= 0 || Size.Height <= 0 || Size.Width > int.MaxValue / SamplesPerPixel / Size.Height)
            {
                throw new InvalidDataException("The Digital Negative samples do not fit in a managed span.");
            }

            return Size.Width * Size.Height * SamplesPerPixel;
        }
    }
}
