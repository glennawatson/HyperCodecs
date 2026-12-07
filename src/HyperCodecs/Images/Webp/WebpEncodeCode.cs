// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>One canonical VP8L code in on-wire bit order.</summary>
/// <param name="Bits">The reversed low bits of the canonical code.</param>
/// <param name="Length">The number of written bits, zero for a singleton tree.</param>
internal readonly record struct WebpEncodeCode(ushort Bits, byte Length);
