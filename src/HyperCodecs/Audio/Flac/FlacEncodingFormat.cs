// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Flac;

/// <summary>The fixed layout of a native FLAC stream being written.</summary>
/// <param name="SampleRate">The sample rate in hertz.</param>
/// <param name="Channels">The number of interleaved channels.</param>
/// <param name="BitsPerSample">The bit depth of each signed sample.</param>
/// <param name="BlockSize">The number of samples per channel in a full frame.</param>
internal readonly record struct FlacEncodingFormat(int SampleRate, int Channels, int BitsPerSample, int BlockSize);
