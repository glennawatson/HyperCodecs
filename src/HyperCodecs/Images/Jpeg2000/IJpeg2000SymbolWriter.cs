// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes decisions to an arithmetic or raw Annex D codeword.</summary>
internal interface IJpeg2000SymbolWriter
{
    /// <summary>Gets whether sign bits bypass context prediction.</summary>
    bool IsRaw { get; }

    /// <summary>Writes one decision and updates the context if arithmetic coding is active.</summary>
    /// <param name="context">The selected probability state.</param>
    /// <param name="value">The bit to write.</param>
    void Write(scoped ref byte context, int value);
}
