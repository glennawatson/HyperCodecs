// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers;

/// <summary>The payload position and presentation clock of a packetized elementary stream.</summary>
/// <param name="PayloadOffset">The first elementary byte, relative to the byte after the packet length.</param>
/// <param name="PresentationTimestamp">The 33-bit presentation clock value, or null if absent.</param>
internal readonly record struct MpegPacketizedElementaryStreamPayloadHeader(int PayloadOffset, long? PresentationTimestamp);
