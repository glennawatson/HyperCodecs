// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>A literal code length or a run in a normal VP8L prefix description.</summary>
/// <param name="Symbol">The symbol in the code-length alphabet.</param>
/// <param name="Extra">The extra bits extending a run symbol.</param>
/// <param name="ExtraBits">The number of extra bits.</param>
/// <param name="Count">The number of lengths described by this symbol.</param>
internal readonly record struct WebpEncodeLengthRun(int Symbol, uint Extra, int ExtraBits, int Count);
