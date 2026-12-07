// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Deflate;

/// <summary>The consecutive canonical codes of one bit length.</summary>
/// <param name="FirstCode">The first code in canonical order.</param>
/// <param name="FirstSymbol">The corresponding start of the symbol range.</param>
/// <param name="Count">The number of codes of this length.</param>
internal readonly record struct DeflateCodeRange(ushort FirstCode, ushort FirstSymbol, ushort Count);
