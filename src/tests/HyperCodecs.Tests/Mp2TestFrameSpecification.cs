// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp3;

namespace HyperCodecs.Tests;

/// <summary>What a test frame of layer 1 or 2 is like. The coded values in the frame come from the seed.</summary>
/// <param name="Layer">The layer, 1 or 2.</param>
/// <param name="Version">The MPEG version.</param>
/// <param name="SampleRateIndex">The two bit sample rate code.</param>
/// <param name="BitRateIndex">The four bit code of the rate, where 0 is free format.</param>
/// <param name="ChannelMode">0 stereo, 1 joint stereo, 2 dual channel, 3 mono.</param>
/// <param name="ModeExtension">The two bit mode extension, which gives the first shared subband of joint stereo.</param>
/// <param name="HasCyclicRedundancyCheck">Whether the frame is protected by a check.</param>
/// <param name="HasPadding">Whether the frame has its padding slot.</param>
/// <param name="Emphasis">The two bit emphasis code.</param>
/// <param name="Seed">The seed of the coded values.</param>
internal readonly record struct Mp2TestFrameSpecification(
    int Layer,
    MpegVersion Version,
    int SampleRateIndex,
    int BitRateIndex,
    int ChannelMode,
    int ModeExtension,
    bool HasCyclicRedundancyCheck,
    bool HasPadding,
    int Emphasis,
    int Seed);
