// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp8;

/// <summary>The selected prediction mode and motion vectors available to it.</summary>
/// <param name="Mode">The codec's prediction mode or adjustment index.</param>
/// <param name="Nearest">The highest scoring nonzero motion predictor.</param>
/// <param name="Near">The second nonzero motion predictor.</param>
/// <param name="Best">The base motion predictor in eighth-sample units.</param>
internal readonly record struct Vp8MotionChoice(Vp8InterMode Mode, Vp8MotionVector Nearest, Vp8MotionVector Near, Vp8MotionVector Best);
