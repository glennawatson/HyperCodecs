// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A darkening toward an image's corners.</summary>
/// <param name="Inner">Where darkening starts, as a share of the distance from the centre to a corner, from 0 to 1.</param>
/// <param name="Outer">Where darkening reaches full strength, as a share of the same distance, at least <paramref name="Inner"/>.</param>
/// <param name="Strength">How dark the corners become, from 0 (unchanged) to 1 (black).</param>
[DebuggerDisplay("ImageVignette {Inner} to {Outer} at {Strength}")]
public readonly record struct ImageVignette(float Inner, float Outer, float Strength);
