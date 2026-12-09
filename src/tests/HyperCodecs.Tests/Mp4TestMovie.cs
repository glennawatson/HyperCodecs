// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Describes a test file: its tracks and the boxes around them.</summary>
/// <param name="Tracks">The tracks.</param>
internal sealed record Mp4TestMovie(params Mp4TestTrack[] Tracks)
{
    /// <summary>Gets the ticks of the movie in a second.</summary>
    internal uint Scale { get; init; } = 1000;

    /// <summary>Gets a value indicating whether the movie header has 64 bit times.</summary>
    internal bool WideHeader { get; init; }

    /// <summary>Gets a value indicating whether the movie header is left out.</summary>
    internal bool OmitHeader { get; init; }

    /// <summary>Gets the movie header to write in place of the usual one.</summary>
    internal byte[]? HeaderOverride { get; init; }

    /// <summary>Gets boxes written inside the movie box after the tracks, such as the movie extends box.</summary>
    internal byte[][] Extras { get; init; } = [];

    /// <summary>Gets the boxes written after the movie box, such as movie fragments.</summary>
    internal byte[] Trailing { get; init; } = [];
}
