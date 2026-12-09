// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Records the decisions of a code-block scan through a reference-type writer.</summary>
/// <param name="raw">Whether sign bits bypass context prediction.</param>
internal sealed class Jpeg2000ClassSymbolWriter(bool raw) : IJpeg2000SymbolWriter
{
    /// <inheritdoc/>
    public bool IsRaw => raw;

    /// <summary>Gets the decisions in the order they were written.</summary>
    internal List<int> Symbols { get; } = [];

    /// <inheritdoc/>
    public void Write(scoped ref byte context, int value) => Symbols.Add(value);
}
