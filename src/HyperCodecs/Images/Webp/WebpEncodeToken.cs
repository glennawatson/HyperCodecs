// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>A literal RGBA word or the VP8L prefix fields of a backward reference.</summary>
/// <param name="Pixel">The literal pixel when <paramref name="Length"/> is one.</param>
/// <param name="Length">The number of pixels represented.</param>
/// <param name="Prefix">The length prefix symbol of a reference.</param>
/// <param name="Distance">The distance prefix symbol of a reference.</param>
/// <param name="Extra">The low extra bits of the reference length.</param>
/// <param name="ExtraBits">The width of the extra length field.</param>
internal readonly record struct WebpEncodeToken(uint Pixel, int Length, int Prefix, int Distance, uint Extra, int ExtraBits);
