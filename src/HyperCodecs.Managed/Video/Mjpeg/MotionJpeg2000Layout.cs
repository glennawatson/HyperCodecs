// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mjpeg;

/// <summary>Describes the video samples produced from a Motion JPEG 2000 codestream.</summary>
/// <param name="Precision">The precision of the output video planes.</param>
/// <param name="HorizontalShift">The horizontal chroma subsampling shift.</param>
/// <param name="VerticalShift">The vertical chroma subsampling shift.</param>
/// <param name="RedGreenBlue">Whether the source components need conversion from RGB.</param>
internal readonly record struct MotionJpeg2000Layout(int Precision, int HorizontalShift, int VerticalShift, bool RedGreenBlue);
