// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Av1;

/// <summary>Metadata for a live frame reference; a default entry has no allocated picture.</summary>
/// <param name="Buffer">One-based index into the owned picture pool.</param>
/// <param name="Kind">The stored picture's coded type.</param>
/// <param name="OrderHint">The stored order hint.</param>
/// <param name="Showable">Whether the picture may be presented by a show-existing header.</param>
/// <param name="DefaultCumulativeDistributionFunction">Whether this frame retains default probabilities.</param>
internal readonly record struct Av1ReferencePicture(int Buffer, Av1FrameKind Kind, int OrderHint, bool Showable, bool DefaultCumulativeDistributionFunction);
