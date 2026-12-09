// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A valid Motion JPEG or Motion JPEG 2000 sample with the track description that goes with it.</summary>
/// <param name="Codec">The codec of the track.</param>
/// <param name="Data">The sample bytes.</param>
/// <param name="Configuration">The track configuration bytes.</param>
/// <param name="Width">The declared width of the track.</param>
/// <param name="Height">The declared height of the track.</param>
internal sealed record MotionJpegSample(MediaCodec Codec, byte[] Data, byte[] Configuration, int Width, int Height);
