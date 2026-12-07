// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Identifies an independently addressable H.263 picture in an elementary stream.</summary>
/// <param name="Offset">The file position of the picture start code.</param>
/// <param name="Length">The coded picture length in bytes.</param>
/// <param name="Clock">The unwrapped picture time in 1.8 MHz ticks.</param>
/// <param name="Duration">The number of ticks before the following picture.</param>
/// <param name="KeyPictureIndex">The index of this picture's nearest preceding intra picture, including itself.</param>
internal readonly record struct H263FilePicture(long Offset, int Length, long Clock, int Duration, int KeyPictureIndex);
