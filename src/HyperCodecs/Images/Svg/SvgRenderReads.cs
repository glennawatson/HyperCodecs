// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Xml;

namespace HyperCodecs.Images.Svg;

/// <summary>
/// What every XML reader of one render shares: one name table, the text that must outlive its element, and the value stores
/// of closed cursors. A render opens a reader for the stylesheet, the reference index and each reference it replays, so sharing
/// the table makes each name outside the SVG vocabulary once per render instead of once per reader. The table's own part is
/// not thread-safe; one render reads on one thread.
/// </summary>
[DebuggerDisplay("SvgRenderReads idle value stores from {_idleValues}")]
internal sealed class SvgRenderReads : IDisposable
{
    /// <summary>The most recently closed cursor's value store; each idle store links to the one closed before it.</summary>
    private SvgTextBlocks? _idleValues;

    /// <summary>Initializes a new instance of the <see cref="SvgRenderReads"/> class.</summary>
    internal SvgRenderReads() =>
        Settings = new()
        {
            CloseInput = true,
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
            NameTable = new SvgNameTable(),
        };

    /// <summary>Gets the text kept for the whole render, such as stylesheet rules and paint references.</summary>
    internal SvgTextBlocks Text { get; } = new();

    /// <summary>Gets the settings for local, forward-only reads, with the render's shared name table.</summary>
    internal XmlReaderSettings Settings { get; }

    /// <summary>Returns the pooled blocks of the kept text and of every idle value store.</summary>
    public void Dispose()
    {
        Text.ReturnBlocks();
        while (_idleValues is { } values)
        {
            _idleValues = values.NextIdle;
            values.NextIdle = null;
            values.ReturnBlocks();
        }
    }

    /// <summary>Takes a value store for a new cursor. Readers nest, so a render needs only as many as its deepest nesting.</summary>
    /// <returns>An empty store.</returns>
    internal SvgTextBlocks TakeValues()
    {
        if (_idleValues is not { } values)
        {
            return new();
        }

        _idleValues = values.NextIdle;
        values.NextIdle = null;
        return values;
    }

    /// <summary>Takes back a closed cursor's value store.</summary>
    /// <param name="values">The store, which no value read through it may still use.</param>
    internal void ReturnValues(SvgTextBlocks values)
    {
        values.Reset();
        values.NextIdle = _idleValues;
        _idleValues = values;
    }
}
