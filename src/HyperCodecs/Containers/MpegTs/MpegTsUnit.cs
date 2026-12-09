// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegTs;

/// <summary>The start of one packetized elementary stream packet's payload in an elementary stream.</summary>
/// <param name="StreamOffset">The offset in the elementary stream of the payload's first byte.</param>
/// <param name="PresentationTimestamp">The 90 kHz presentation time of the payload's first access unit, when the packet has one.</param>
/// <param name="RandomAccess">Whether the transport packet that started the packetized elementary stream packet marks a point where decoding can start.</param>
internal readonly record struct MpegTsUnit(long StreamOffset, long? PresentationTimestamp, bool RandomAccess);
