// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The frame-lattice predictors and field selections for one prediction direction.</summary>
/// <param name="Top">The predictor for frame motion or the top destination field.</param>
/// <param name="Bottom">The predictor for the bottom destination field.</param>
/// <param name="TopReference">The reference parity for the top prediction.</param>
/// <param name="BottomReference">The reference parity for the bottom prediction.</param>
internal readonly record struct MpegVideoMotionDirection(MpegVideoVector Top, MpegVideoVector Bottom, int TopReference, int BottomReference);
