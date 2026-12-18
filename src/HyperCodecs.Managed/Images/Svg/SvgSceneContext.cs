// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>Owns document references and expansion limits for one render.</summary>
/// <param name="source">The original replayable SVG or SVGZ input.</param>
/// <param name="active">Caller-owned slots for the active reference chain.</param>
/// <param name="reads">The render's shared reader settings and kept text.</param>
/// <param name="sheet">The internal CSS rules, if any.</param>
/// <param name="definitions">The reference map, if collected with the stylesheet.</param>
internal ref struct SvgSceneContext(ReadOnlyMemory<byte> source, Span<int> active, SvgRenderReads reads, SvgCssSheet? sheet, Dictionary<string, SvgDefinition>? definitions)
{
    /// <summary>Bounds nested use instances independently of XML depth.</summary>
    internal const int MaximumReferenceDepth = 32;

    /// <summary>Bounds total work from repeated use instances.</summary>
    private const int MaximumElements = 100_000;

    /// <summary>Bounds total memory held by nested isolated opacity layers.</summary>
    private const int MaximumLayerBytes = 0x10000000;

    /// <summary>Bounds cached rectangle recipes beyond the inline slot.</summary>
    private const int MaximumAdditionalRectangles = 15;

    /// <summary>The allocated slots for the active reference chain.</summary>
    private readonly Span<int> _active = active;

    /// <summary>The identifier index, containing no XML nodes.</summary>
    private Dictionary<string, SvgDefinition>? _identifiers = definitions;

    /// <summary>The first rectangle recipe, kept with the paint state.</summary>
    private SvgRectangleInstance _firstRectangle;

    /// <summary>The source position of the inline recipe, or -1 when empty.</summary>
    private int _firstRectangleStart = -1;

    /// <summary>The other repeated rectangle recipes keyed by source start tag.</summary>
    private Dictionary<int, SvgRectangleInstance>? _rectangleInstances;

    /// <summary>The most recent uncached rectangle candidate, before it has been used twice.</summary>
    private int _rectangleCandidate;

    /// <summary>The number of occupied reference slots.</summary>
    private int _referenceDepth;

    /// <summary>The number of visited graphical elements, including instances.</summary>
    private int _elements;

    /// <summary>The combined extent of the active opacity layers.</summary>
    private int _layerBytes;

    /// <summary>Initializes a new instance of the <see cref="SvgSceneContext"/> struct without local CSS.</summary>
    /// <param name="source">The original replayable SVG or SVGZ input.</param>
    /// <param name="active">Caller-owned slots for the active reference chain.</param>
    /// <param name="reads">The render's shared reader settings and kept text.</param>
    internal SvgSceneContext(ReadOnlyMemory<byte> source, Span<int> active, SvgRenderReads reads)
        : this(source, active, reads, null, null)
    {
    }

    /// <summary>Gets the author stylesheets used by this render.</summary>
    internal readonly SvgCssSheet? Sheet { get; } = sheet;

    /// <summary>Reserves space for another isolated layer.</summary>
    /// <param name="count">The required byte count.</param>
    /// <exception cref="InvalidDataException">The active layers exceed the memory limit.</exception>
    internal void ReserveLayer(int count)
    {
        if (count > MaximumLayerBytes - _layerBytes)
        {
            throw new InvalidDataException("The SVG opacity layers exceed the raster memory limit.");
        }

        _layerBytes += count;
    }

    /// <summary>Releases the reservation when an isolated layer is returned.</summary>
    /// <param name="count">The byte count reserved for that layer.</param>
    internal void ReleaseLayer(int count) => _layerBytes -= count;

    /// <summary>Charges one visit against the scene's expansion budget.</summary>
    /// <exception cref="InvalidDataException">The document expands to too many graphical elements.</exception>
    internal void Visit()
    {
        _elements++;
        if (_elements > MaximumElements)
        {
            throw new InvalidDataException("The SVG instance tree is too large.");
        }
    }

    /// <summary>Finds the first element with the requested identifier.</summary>
    /// <param name="identifier">The same-document identifier without its fragment prefix.</param>
    /// <param name="cancellationToken">Cancels building the document index.</param>
    /// <returns>The matching definition, if any.</returns>
    internal SvgDefinition? Find(ReadOnlySpan<char> identifier, CancellationToken cancellationToken)
    {
        _identifiers ??= SvgDefinitionIndex.Read(source, reads, cancellationToken);
        return _identifiers.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(identifier, out var definition) ? definition : null;
    }

    /// <summary>Gets a rectangle previously computed for the specified use viewport and inheritance.</summary>
    /// <param name="start">The source position identifying the fixed shadow-tree selector ancestry.</param>
    /// <param name="inherited">The current style and viewport supplied by use.</param>
    /// <param name="instance">The prepared rectangle, when reusable.</param>
    /// <returns>True when the saved rectangle's context matches.</returns>
    internal readonly bool TryGetRectangle(int start, in SvgFrame inherited, out SvgRectangleInstance instance)
    {
        if (_firstRectangleStart == start)
        {
            instance = _firstRectangle;
        }
        else
        {
            instance = default;
            if (_rectangleInstances is null || !_rectangleInstances.TryGetValue(start, out instance))
            {
                return false;
            }
        }

        return instance.Viewport == inherited.Viewport && instance.InheritedStyle == inherited.Style;
    }

    /// <summary>Checks whether a simple target can populate the inline slot or the reuse cache.</summary>
    /// <param name="target">The target's name and source start tag range.</param>
    /// <returns>True when the target has no saved recipe and qualifies for caching.</returns>
    internal bool ShouldPrepareRectangle(SvgDefinition target)
    {
        if (!IsRectangleCandidate(target) || _firstRectangleStart == target.Start || _rectangleInstances is { Count: >= MaximumAdditionalRectangles }
            || _rectangleInstances?.ContainsKey(target.Start) is true)
        {
            return false;
        }

        var repeated = _rectangleCandidate == target.Start;
        _rectangleCandidate = target.Start;
        return _firstRectangleStart < 0 || repeated;
    }

    /// <summary>Saves a prepared analytical rectangle for later instances.</summary>
    /// <param name="start">The target's source start position.</param>
    /// <param name="instance">The immutable geometry and presentation recipe.</param>
    internal void SaveRectangle(int start, in SvgRectangleInstance instance)
    {
        if (_firstRectangleStart < 0)
        {
            _firstRectangle = instance;
            _firstRectangleStart = start;
            return;
        }

        _rectangleInstances ??= [];
        _ = _rectangleInstances.TryAdd(start, instance);
    }

    /// <summary>Opens a separate forward reader at an indexed target, without moving the painting reader.</summary>
    /// <param name="definition">The indexed XML range to open.</param>
    /// <param name="cancellationToken">Cancels seeking to the target.</param>
    /// <returns>The owned reader positioned on the target's start tag.</returns>
    /// <exception cref="InvalidDataException">The indexed definition is missing from the source.</exception>
    internal SvgXmlCursor OpenReference(SvgDefinition definition, CancellationToken cancellationToken)
    {
        var cursor = SvgMarkup.Open(source, reads, cancellationToken);
        try
        {
            while (cursor.Position < definition.Start)
            {
                if (!cursor.Read())
                {
                    throw new InvalidDataException("The SVG reference is missing from the source.");
                }
            }

            return cursor;
        }
        catch
        {
            cursor.Dispose();
            throw;
        }
    }

    /// <summary>Rejects cycles and excessive nesting before opening another reference.</summary>
    /// <param name="position">The target's unique start position.</param>
    /// <returns>True if this target is not already active.</returns>
    /// <exception cref="InvalidDataException">The references exceed the nesting limit.</exception>
    internal bool EnterReference(int position)
    {
        if (_referenceDepth >= _active.Length)
        {
            throw new InvalidDataException("The SVG contains too many nested references.");
        }

        if (_active[.._referenceDepth].Contains(position))
        {
            return false;
        }

        _active[_referenceDepth] = position;
        _referenceDepth++;
        return true;
    }

    /// <summary>Removes the innermost completed reference from the active chain.</summary>
    internal void LeaveReference() => _referenceDepth--;

    /// <summary>Tests the indexed bounds for a direct rectangle or a single-child group.</summary>
    /// <param name="target">The referenced source range.</param>
    /// <returns>Whether streaming this target can prepare a small rectangle recipe.</returns>
    private static bool IsRectangleCandidate(SvgDefinition target) =>
        target.Name == "rect" ? target.End == target.Start : target.Name is "g" or "a" && target.End == target.Start + 1;
}
