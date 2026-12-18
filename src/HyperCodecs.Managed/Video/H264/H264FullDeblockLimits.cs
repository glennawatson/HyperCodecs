// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Describes how to filter the lines of an edge.</summary>
/// <param name="Alpha">The threshold on the step across the edge.</param>
/// <param name="Beta">The threshold on the steps along each side of the edge.</param>
/// <param name="ClipRow">The offset in <see cref="H264DeblockTables.ClippingThresholdZero"/> of the row for the strength, or -1 for the strongest edges.</param>
/// <param name="BaseClip">The clipping threshold of the filter of weak edges, scaled for the bit depth.</param>
/// <param name="ChromaStyle">Whether the edge is filtered the way chroma edges are, which changes only the sample next to the edge.</param>
/// <param name="Maximum">The largest sample value.</param>
internal readonly record struct H264FullDeblockLimits(int Alpha, int Beta, int ClipRow, int BaseClip, bool ChromaStyle, int Maximum);
