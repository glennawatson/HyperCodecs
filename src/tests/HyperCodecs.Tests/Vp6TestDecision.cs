// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One decision to range code.</summary>
/// <param name="One">Whether the decision is one.</param>
/// <param name="Probability">The probability of zero out of 256.</param>
internal readonly record struct Vp6TestDecision(bool One, int Probability);
