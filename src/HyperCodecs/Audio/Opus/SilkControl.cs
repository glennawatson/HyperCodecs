// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>What the Opus layer tells the SILK layer about the packet it is decoding.</summary>
/// <param name="Channels">The channels of the output.</param>
/// <param name="InternalChannels">The channels the stream codes.</param>
/// <param name="InternalRateHertz">The sampling rate of the SILK layer: 8000, 12000 or 16000.</param>
/// <param name="PayloadMilliseconds">The milliseconds of sound in the packet's frame: 10, 20, 40 or 60.</param>
internal readonly record struct SilkControl(int Channels, int InternalChannels, int InternalRateHertz, int PayloadMilliseconds);
