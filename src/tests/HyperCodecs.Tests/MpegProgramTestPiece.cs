// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One packetized elementary stream payload of a test stream: its length and the presentation time its packet gave.</summary>
/// <param name="Length">The bytes of the payload.</param>
/// <param name="Timestamp">The 90 kHz presentation time, or <see langword="null"/> for none.</param>
internal sealed record MpegProgramTestPiece(int Length, long? Timestamp);
