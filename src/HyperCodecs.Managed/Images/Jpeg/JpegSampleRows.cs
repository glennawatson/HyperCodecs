// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Provides the corresponding row of each available component plane.</summary>
/// <param name="samples">The full-resolution component planes.</param>
/// <param name="planeLength">The number of samples in each plane.</param>
/// <param name="offset">The row's offset within a plane.</param>
/// <param name="width">The number of samples in the row.</param>
internal readonly ref struct JpegSampleRows(ReadOnlySpan<byte> samples, int planeLength, int offset, int width)
{
    /// <summary>The index of the third component plane.</summary>
    private const int ThirdPlane = 2;

    /// <summary>The index of the fourth component plane.</summary>
    private const int FourthPlane = 3;

    /// <summary>The decoded component samples in plane order.</summary>
    private readonly ReadOnlySpan<byte> _samples = samples;

    /// <summary>Gets the first component row.</summary>
    internal ReadOnlySpan<byte> First => _samples.Slice(offset, width);

    /// <summary>Gets the second component row for a colour JPEG.</summary>
    internal ReadOnlySpan<byte> Second => _samples.Slice(offset + planeLength, width);

    /// <summary>Gets the third component row for a colour JPEG.</summary>
    internal ReadOnlySpan<byte> Third => _samples.Slice(offset + (ThirdPlane * planeLength), width);

    /// <summary>Gets the fourth component row for a CMYK or YCCK JPEG.</summary>
    internal ReadOnlySpan<byte> Fourth => _samples.Slice(offset + (FourthPlane * planeLength), width);
}
