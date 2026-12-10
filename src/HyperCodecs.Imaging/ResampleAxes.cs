// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>The horizontal and vertical weights of a two-pass filter.</summary>
/// <param name="Across">The horizontal weights.</param>
/// <param name="Down">The vertical weights.</param>
internal readonly record struct ResampleAxes(ResampleAxis Across, ResampleAxis Down);
