// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The coefficient plane and its row stride.</summary>
/// <param name="samples">The writable component buffer.</param>
/// <param name="width">The number of coefficients per row.</param>
internal readonly ref struct Jpeg2000TileComponentPlane(Span<int> samples, int width)
{
    /// <summary>Initializes a new instance of the <see cref="Jpeg2000TileComponentPlane"/> struct for wide coefficients.</summary>
    /// <param name="wideSamples">The writable 64-bit coefficient plane.</param>
    /// <param name="width">The number of coefficients per row.</param>
    internal Jpeg2000TileComponentPlane(Span<long> wideSamples, int width)
        : this(default(Span<int>), width)
    {
        WideSamples = wideSamples;
    }

    /// <summary>Gets the writable component buffer.</summary>
    internal Span<int> Samples { get; } = samples;

    /// <summary>Gets the 64-bit component samples when decoding a wide reversible tile.</summary>
    internal Span<long> WideSamples { get; }

    /// <summary>Gets the distance between row starts.</summary>
    internal int Width { get; } = width;
}
