// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The top-left location of a symbol and its combination with a packed destination.</summary>
/// <param name="X">The destination column of the symbol's first pixel.</param>
/// <param name="Y">The destination row of the symbol's first pixel.</param>
/// <param name="Operation">The text region's symbol combination operator.</param>
internal readonly record struct SymbolPlacement(long X, long Y, byte Operation);
