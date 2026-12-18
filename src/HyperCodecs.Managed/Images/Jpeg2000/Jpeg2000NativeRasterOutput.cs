// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The selected presentation and its borrowed raster.</summary>
/// <param name="channels">The logical colour and opacity associations.</param>
/// <param name="profile">The matrix or grayscale transform, if selected.</param>
/// <param name="destination">The packed RGBA output.</param>
internal readonly ref struct Jpeg2000NativeRasterOutput(Jp2Channels channels, IccMatrixTransform profile, Span<byte> destination)
{
    /// <summary>Gets the selected Lab parameters and channel order.</summary>
    internal Jpeg2000CieLabLayout Lab { get; init; }

    /// <summary>Gets the logical channels.</summary>
    internal Jp2Channels Channels { get; } = channels;

    /// <summary>Gets the optional matrix transform.</summary>
    internal IccMatrixTransform Profile { get; } = profile;

    /// <summary>Gets the optional device-to-PCS lookup.</summary>
    internal IccLookupTransform Lookup { get; init; }

    /// <summary>Gets the lookup's logical channels in profile order.</summary>
    internal ReadOnlySpan<byte> DeviceChannels { get; init; }

    /// <summary>Gets the packed destination.</summary>
    internal Span<byte> Destination { get; } = destination;
}
