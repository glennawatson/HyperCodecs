// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One header of an MPEG video packet: its start code byte and the bytes after the start code.</summary>
/// <param name="Marker">The start code byte.</param>
/// <param name="Payload">The bytes that follow the start code.</param>
internal readonly record struct HeaderPacket(byte Marker, byte[] Payload);
