// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Supplies pseudo-random decisions to a code-block scan through a reference-type reader.</summary>
/// <param name="raw">Whether sign bits arrive without context prediction.</param>
/// <param name="seed">The initial noise state.</param>
internal sealed class Jpeg2000ClassSymbolReader(bool raw, uint seed) : IJpeg2000SymbolReader
{
    /// <summary>The noise state.</summary>
    private uint _state = seed;

    /// <inheritdoc/>
    public bool IsRaw => raw;

    /// <inheritdoc/>
    public int Read(ref byte context) => Jpeg2000TestNoise.Next(ref _state, Jpeg2000SpanSymbolReader.Symbols);
}
