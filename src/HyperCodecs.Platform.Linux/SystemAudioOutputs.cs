// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Platform.Audio.Linux;

namespace HyperCodecs.Platform.Audio;

/// <summary>Makes the PulseAudio sound output, which PipeWire also provides.</summary>
internal static class SystemAudioOutputs
{
    /// <summary>Makes the output.</summary>
    /// <returns>The output, which starts only when libpulse-simple loads and a sound server answers.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IStreamingAudioOutput? Create() => new PulseStreamingAudioOutput();
}
