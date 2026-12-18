// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>One complete, composited frame of a raster animation.</summary>
/// <param name="Pixels">Borrowed packed, top-down RGBA8 pixels with straight alpha.</param>
/// <param name="Delay">How long to display the frame.</param>
[System.Diagnostics.DebuggerDisplay("ImageAnimationFrame: {ToString(),nq}")]
public readonly record struct ImageAnimationFrame(ReadOnlyMemory<byte> Pixels, TimeSpan Delay);
