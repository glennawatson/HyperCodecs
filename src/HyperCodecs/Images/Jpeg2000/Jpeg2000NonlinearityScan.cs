// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Indexes nonlinear markers without copying their parameters or reading the packets.</summary>
internal ref struct Jpeg2000NonlinearityScan
{
    /// <summary>The original codestream bytes.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The main-header marker positions, with the default in the last slot.</summary>
    private readonly Span<int> _main;

    /// <summary>The current tile marker positions, with the default in the last slot.</summary>
    private readonly Span<int> _tile;

    /// <summary>The number of tiles in SIZ.</summary>
    private readonly int _tiles;

    /// <summary>The position of the next tile-part.</summary>
    private int _cursor;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000NonlinearityScan"/> struct.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="layout">The validated SIZ layout.</param>
    /// <param name="main">One offset slot per component plus the default.</param>
    /// <param name="tile">Reusable offset slots for each tile.</param>
    /// <param name="token">Cancels reading the marker scopes.</param>
    internal Jpeg2000NonlinearityScan(ReadOnlySpan<byte> source, in Jpeg2000HeaderLayout layout, Span<int> main, Span<int> tile, CancellationToken token)
    {
        _source = source;
        _main = main;
        _tile = tile;
        _tiles = layout.Grid.Count;
        _cursor = IndexScope(source, layout.Position, Jpeg2000Header.StartTilePart, main, token);
    }

    /// <summary>Advances to the next first tile-part, ignoring compressed data and continuation parts.</summary>
    /// <param name="token">Cancels inspecting tile headers.</param>
    /// <param name="index">The raster index when a tile was found.</param>
    /// <returns>Whether there is another tile.</returns>
    internal bool MoveNext(CancellationToken token, out int index)
    {
        var terminal = _source.Length - sizeof(ushort);
        while (_cursor < terminal)
        {
            var tile = Jpeg2000Header.ReadTilePart(_source, ref _cursor, _tiles, terminal, token);
            if (tile.Number != 0)
            {
                continue;
            }

            SetTile(tile.Overrides.Nonlinearity, token);
            index = tile.Index;
            return true;
        }

        Jpeg2000Header.ValidateEnd(_source, _cursor);
        index = -1;
        return false;
    }

    /// <summary>Selects the first tile-part's definitions after its header has been bounded.</summary>
    /// <param name="start">The first NLT marker, or zero if the tile inherits the main header.</param>
    /// <param name="token">Cancels indexing the scope.</param>
    internal readonly void SetTile(int start, CancellationToken token)
    {
        if (start == 0)
        {
            _tile.Clear();
            return;
        }

        _ = IndexScope(_source, start, Jpeg2000Header.StartData, _tile, token);
    }

    /// <summary>Finds the effective transform in the precedence order defined by T.801 A.3.10.</summary>
    /// <param name="component">The component index.</param>
    /// <returns>The selected transform, or a no-op value.</returns>
    internal readonly Jpeg2000NonlinearityMarker GetTransform(int component)
    {
        if (_main.IsEmpty)
        {
            return default;
        }

        var lengthOffset = _tile[component];
        if (lengthOffset == 0)
        {
            lengthOffset = _tile[^1];
        }

        if (lengthOffset == 0)
        {
            lengthOffset = _main[component];
        }

        if (lengthOffset == 0)
        {
            lengthOffset = _main[^1];
        }

        return lengthOffset == 0 ? default : Jpeg2000NonlinearityMarker.Borrow(Jpeg2000Header.ReadParameter(_source, lengthOffset));
    }

    /// <summary>Converts reconstructed samples and describes their new precision.</summary>
    /// <param name="component">The tile component index.</param>
    /// <param name="plane">The original plane geometry and SIZ precision.</param>
    /// <param name="samples">The samples to convert, or empty when only the descriptor is needed.</param>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>The same geometry with the selected output precision.</returns>
    internal readonly Jpeg2000ComponentPlane Apply(int component, in Jpeg2000ComponentPlane plane, Span<int> samples, CancellationToken token)
    {
        var transform = GetTransform(component);
        if (!transform.IsActive)
        {
            return plane;
        }

        var precision = transform.GetOutputPrecision(plane.Precision);
        Jpeg2000NonlinearPlanes.ValidateOutput(precision, Jpeg2000SamplePrecision.MaximumNativeBits);
        transform.Apply(samples, plane.Precision, token);
        return plane with { Precision = precision };
    }

    /// <summary>Records the location of each unique transform within one header.</summary>
    /// <param name="source">The codestream up to the bounded end of the header.</param>
    /// <param name="cursor">The first marker to inspect.</param>
    /// <param name="terminal">The marker terminating this scope.</param>
    /// <param name="offsets">The component and default offset slots.</param>
    /// <param name="token">Cancels header traversal.</param>
    /// <returns>The location of the first terminal marker.</returns>
    /// <exception cref="InvalidDataException">A selector is out of bounds or a definition is repeated.</exception>
    private static int IndexScope(ReadOnlySpan<byte> source, int cursor, ushort terminal, Span<int> offsets, CancellationToken token)
    {
        offsets.Clear();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var marker = Jpeg2000Header.ReadHeaderMarker(source, ref cursor, token);
            if (marker == terminal)
            {
                return cursor - sizeof(ushort);
            }

            var lengthOffset = cursor;
            var payload = Jpeg2000Header.ReadSegment(source, ref cursor);
            if (marker != Jpeg2000NonlinearityMarker.Code)
            {
                continue;
            }

            var selector = Jpeg2000NonlinearityMarker.GetComponent(payload);
            var componentCount = offsets.Length - 1;
            var component = selector == Jpeg2000NonlinearityMarker.AllComponents ? componentCount : selector;
            if ((selector != Jpeg2000NonlinearityMarker.AllComponents && selector >= componentCount) || offsets[component] != 0)
            {
                throw new InvalidDataException("Invalid or repeated JPEG 2000 nonlinear component selector.");
            }

            _ = Jpeg2000NonlinearityMarker.Read(payload, token);
            offsets[component] = lengthOffset;
        }
    }
}
