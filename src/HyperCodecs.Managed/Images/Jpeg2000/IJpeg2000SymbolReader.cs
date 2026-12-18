// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads a binary symbol from an Annex D arithmetic or bypass coding pass.</summary>
internal interface IJpeg2000SymbolReader
{
    /// <summary>Gets whether sign bits arrive without context prediction.</summary>
    bool IsRaw { get; }

    /// <summary>Reads one bit and updates the context when arithmetic coding is active.</summary>
    /// <param name="context">The arithmetic context state.</param>
    /// <returns>The decoded bit.</returns>
    int Read(ref byte context);
}
