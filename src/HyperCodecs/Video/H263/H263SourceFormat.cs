// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The source format signalled by a picture header.</summary>
/// <param name="Code">The source format code.</param>
/// <param name="Geometry">The visible and coded dimensions and group layout.</param>
/// <param name="SampleAspectRatio">The pixel aspect ratio used for display.</param>
internal readonly record struct H263SourceFormat(int Code, H263Format Geometry, VideoSampleAspectRatio SampleAspectRatio)
{
    /// <summary>The OPPTYPE source format code indicating CPFMT.</summary>
    internal const int CustomCode = 6;

    /// <summary>The horizontal part of the standard pixel aspect ratio.</summary>
    private const int StandardAspectWidth = 12;

    /// <summary>The vertical part of the standard pixel aspect ratio.</summary>
    private const int StandardAspectHeight = 11;

    /// <summary>Gets the pixel aspect ratio defined for all standard H.263 formats.</summary>
    internal static VideoSampleAspectRatio StandardAspect => new(StandardAspectWidth, StandardAspectHeight);

    /// <summary>Looks up the dimensions and aspect ratio of a standard format.</summary>
    /// <param name="code">The standard picture format code.</param>
    /// <returns>The associated format.</returns>
    internal static H263SourceFormat FromCode(int code) => new(code, H263Format.FromCode(code), StandardAspect);
}
