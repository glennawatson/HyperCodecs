// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One stream of a test program map table.</summary>
/// <param name="StreamType">The stream type.</param>
/// <param name="PacketIdentifier">The packet identifier.</param>
internal readonly record struct MpegTsTestStream(int StreamType, int PacketIdentifier);
