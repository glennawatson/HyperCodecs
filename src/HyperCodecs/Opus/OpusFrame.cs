// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>Where one frame lies in an Opus packet.</summary>
/// <param name="Offset">The offset of the frame's first byte in the packet.</param>
/// <param name="Length">The bytes in the frame; zero for a frame that was lost and is concealed.</param>
internal readonly record struct OpusFrame(int Offset, int Length);
