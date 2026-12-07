// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A complete FLAC stream and its original samples.</summary>
/// <param name="Encoded">The FLAC stream bytes.</param>
/// <param name="Samples">The interleaved 32-bit PCM.</param>
internal sealed record FlacWideStereoInputFixture(byte[] Encoded, int[] Samples);
