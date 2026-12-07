// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>A frame control and the location of its compressed image.</summary>
/// <param name="Control">The frame rectangle and operations.</param>
/// <param name="FirstPayload">The first nonempty slice of frame data.</param>
/// <param name="CompressedLength">The total compressed byte count, excluding sequence numbers.</param>
internal readonly record struct PngAnimationFrame(PngFrameControl Control, PngChunk FirstPayload, int CompressedLength);
