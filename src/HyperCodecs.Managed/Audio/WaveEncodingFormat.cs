// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Audio;

/// <summary>Describes the interleaved samples to store in a WAVE file.</summary>
/// <param name="SampleRate">The sample frames per second.</param>
/// <param name="Channels">The samples per frame.</param>
/// <param name="SampleFormat">The representation of each sample.</param>
/// <param name="ChannelMask">Speaker positions in WAVE bit order, or zero when unspecified.</param>
[DebuggerDisplay("{SampleFormat}: {Channels} ch at {SampleRate} Hz")]
public readonly record struct WaveEncodingFormat(int SampleRate, int Channels, WaveSampleFormat SampleFormat, uint ChannelMask)
{
    /// <summary>Initializes a new instance of the <see cref="WaveEncodingFormat"/> struct.</summary>
    /// <param name="sampleRate">The sample frames per second.</param>
    /// <param name="channels">The samples per frame.</param>
    /// <param name="sampleFormat">The representation of each sample.</param>
    public WaveEncodingFormat(int sampleRate, int channels, WaveSampleFormat sampleFormat)
        : this(sampleRate, channels, sampleFormat, 0)
    {
    }
}
