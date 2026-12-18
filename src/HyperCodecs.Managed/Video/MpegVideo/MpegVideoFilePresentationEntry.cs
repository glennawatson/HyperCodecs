// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Links a presentation order number to the corresponding decode-order packet.</summary>
/// <param name="Order">The unwrapped temporal reference in the group.</param>
/// <param name="PacketIndex">The decode-order index of the packet.</param>
internal readonly record struct MpegVideoFilePresentationEntry(int Order, int PacketIndex);
