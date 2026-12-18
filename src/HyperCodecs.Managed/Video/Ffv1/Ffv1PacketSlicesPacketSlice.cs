// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>The location of an arithmetic block before its footer.</summary>
/// <param name="Offset">Its start in the packet.</param>
/// <param name="Length">Its payload length.</param>
internal readonly record struct Ffv1PacketSlicesPacketSlice(int Offset, int Length);
