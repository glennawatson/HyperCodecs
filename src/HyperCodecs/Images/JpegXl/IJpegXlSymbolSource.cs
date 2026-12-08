// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Decodes entropy tokens from either a prefix code or an asymmetric numeral system table.</summary>
internal interface IJpegXlSymbolSource
{
    /// <summary>Reads the next token.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="state">The running asymmetric numeral system state, unused by prefix codes.</param>
    /// <returns>The decoded token.</returns>
    int ReadSymbol(ref JpegXlBits bits, ref uint state);
}
