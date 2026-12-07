// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>The progression markers to write for the generated image.</summary>
/// <param name="Volumes">The packet volumes in transmission order.</param>
/// <param name="InTileParts">Whether to put each declaration in its own tile-part instead of the main header.</param>
internal sealed record Jpeg2000SubsampledInputProgressions(Jpeg2000ProgressionVolumesVolume[] Volumes, bool InTileParts);
