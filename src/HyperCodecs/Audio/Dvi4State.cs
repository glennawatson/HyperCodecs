// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Audio;

/// <summary>The adaptive state carried between mono DVI4 audio payloads.</summary>
/// <param name="Predictor">The last reconstructed linear PCM sample.</param>
/// <param name="StepIndex">The current IMA step index, from 0 through 88.</param>
[DebuggerDisplay("{Predictor}, step {StepIndex}")]
public readonly record struct Dvi4State(short Predictor, byte StepIndex);
