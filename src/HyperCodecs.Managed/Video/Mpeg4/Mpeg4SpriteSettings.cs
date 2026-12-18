// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The global motion compensation settings of a video object layer (ISO/IEC 14496-2 section 6.2.3).</summary>
/// <param name="UsesGlobalMotion">Whether sprite pictures warp the previous picture.</param>
/// <param name="WarpPoints">The number of warping points each sprite picture codes, from 0 to 3.</param>
/// <param name="Accuracy">The precision of the warping vectors, from 0 for half sample to 3 for sixteenth sample.</param>
/// <param name="BrightnessChange">Whether sprite pictures code a brightness change.</param>
internal readonly record struct Mpeg4SpriteSettings(bool UsesGlobalMotion, int WarpPoints, int Accuracy, bool BrightnessChange);
