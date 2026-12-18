// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Audio;

/// <summary>The sample representation stored in a WAVE file.</summary>
public enum WaveSampleFormat
{
    /// <summary>Signed 16-bit integer PCM.</summary>
    Pcm16 = 0,

    /// <summary>Unsigned 8-bit integer PCM; 128 is silence.</summary>
    Pcm8 = 1,

    /// <summary>Signed 24-bit integer PCM, packed in three bytes.</summary>
    Pcm24 = 2,

    /// <summary>Signed 32-bit integer PCM.</summary>
    Pcm32 = 3,

    /// <summary>32-bit IEEE floating point.</summary>
    Float32 = 4,

    /// <summary>64-bit IEEE floating point.</summary>
    Float64 = 5,

    /// <summary>8-bit G.711 A-law code words.</summary>
    ALaw = 6,

    /// <summary>8-bit G.711 mu-law code words.</summary>
    MuLaw = 7,
}
