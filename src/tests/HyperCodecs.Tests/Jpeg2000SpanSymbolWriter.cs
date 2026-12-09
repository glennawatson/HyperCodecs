// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Records the decisions of a code-block scan through a value-type writer.</summary>
internal ref struct Jpeg2000SpanSymbolWriter : IJpeg2000SymbolWriter
{
    /// <summary>The space for the decisions.</summary>
    private readonly Span<int> _target;

    /// <summary>Whether sign bits bypass context prediction.</summary>
    private readonly bool _raw;

    /// <summary>The number of decisions written so far.</summary>
    private int _count;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000SpanSymbolWriter"/> struct.</summary>
    /// <param name="target">The space for the decisions.</param>
    /// <param name="raw">Whether sign bits bypass context prediction.</param>
    internal Jpeg2000SpanSymbolWriter(Span<int> target, bool raw)
    {
        _target = target;
        _raw = raw;
    }

    /// <inheritdoc/>
    public readonly bool IsRaw => _raw;

    /// <summary>Gets the decisions in the order they were written.</summary>
    internal readonly ReadOnlySpan<int> Symbols => _target[.._count];

    /// <inheritdoc/>
    public void Write(scoped ref byte context, int value)
    {
        _target[_count] = value;
        _count++;
    }
}
