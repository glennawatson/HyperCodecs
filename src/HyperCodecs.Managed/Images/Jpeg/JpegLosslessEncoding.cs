// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The unsigned sample layout of an interleaved lossless JPEG frame.</summary>
/// <param name="Size">The frame width and height in pixels.</param>
/// <param name="Precision">The number of encoded bits per component sample.</param>
/// <param name="Components">The number of component samples per pixel.</param>
internal readonly record struct JpegLosslessEncoding(ImageSize Size, int Precision, int Components)
{
    /// <summary>The smallest sample depth in T.81 Annex H.</summary>
    internal const int MinimumPrecision = 2;

    /// <summary>The greatest sample depth in T.81 Annex H.</summary>
    internal const int MaximumPrecision = 16;

    /// <summary>The maximum component count in the encoder's single interleaved scan.</summary>
    internal const int MaximumComponents = 4;

    /// <summary>The number of components in RGB colour.</summary>
    internal const int RedGreenBlueComponents = 3;

    /// <summary>The largest frame dimension in the SOF3 header.</summary>
    private const int MaximumDimension = ushort.MaxValue;

    /// <summary>Gets the initial Annex H predictor for the first sample of each component.</summary>
    internal int Initial => 1 << (Precision - 1);

    /// <summary>Validates the dimensions and the profile's supported precision and component count.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A dimension, precision or component count is outside the profile.</exception>
    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Size.Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Size.Width, MaximumDimension);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Size.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Size.Height, MaximumDimension);
        ArgumentOutOfRangeException.ThrowIfLessThan(Precision, MinimumPrecision);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Precision, MaximumPrecision);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Components);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Components, MaximumComponents);
    }
}
