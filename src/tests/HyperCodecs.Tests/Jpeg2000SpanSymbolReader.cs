// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Supplies pseudo-random decisions to a code-block scan through a value-type reader.</summary>
internal ref struct Jpeg2000SpanSymbolReader : IJpeg2000SymbolReader
{
    /// <summary>The number of distinct decisions.</summary>
    internal const int Symbols = 2;

    /// <summary>Whether sign bits arrive without context prediction.</summary>
    private readonly bool _raw;

    /// <summary>The noise state.</summary>
    private uint _state;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000SpanSymbolReader"/> struct.</summary>
    /// <param name="raw">Whether sign bits arrive without context prediction.</param>
    /// <param name="seed">The initial noise state.</param>
    internal Jpeg2000SpanSymbolReader(bool raw, uint seed)
    {
        _raw = raw;
        _state = seed;
    }

    /// <inheritdoc/>
    public readonly bool IsRaw => _raw;

    /// <inheritdoc/>
    public int Read(ref byte context) => Jpeg2000TestNoise.Next(ref _state, Symbols);
}
