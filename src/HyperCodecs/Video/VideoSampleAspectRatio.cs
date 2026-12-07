// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs;

/// <summary>The width of one video sample relative to its height. The default is unspecified.</summary>
/// <param name="Width">The horizontal part of the ratio.</param>
/// <param name="Height">The vertical part of the ratio.</param>
[System.Diagnostics.DebuggerDisplay("{Width}:{Height}")]
public readonly record struct VideoSampleAspectRatio(int Width, int Height);
