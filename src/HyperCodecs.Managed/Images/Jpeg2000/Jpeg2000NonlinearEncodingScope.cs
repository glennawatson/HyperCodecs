// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Resolves a tile's encoding transforms in component order.</summary>
internal ref struct Jpeg2000NonlinearEncodingScope
{
    /// <summary>The shift from the source index to the component selector in a marker sort key.</summary>
    internal const int ComponentShift = sizeof(uint) * Jpeg2000SamplePrecision.ByteBits;

    /// <summary>The validated main-header and tile-header definitions.</summary>
    private readonly ReadOnlySpan<Jpeg2000NonlinearTransformSegment> _transforms;

    /// <summary>The inherited main default or null.</summary>
    private readonly int? _mainDefault;

    /// <summary>The tile default or null.</summary>
    private readonly int? _tileDefault;

    /// <summary>The unvisited main-header transforms.</summary>
    private ReadOnlySpan<ulong> _main;

    /// <summary>The unvisited tile-header transforms.</summary>
    private ReadOnlySpan<ulong> _tile;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000NonlinearEncodingScope"/> struct.</summary>
    /// <param name="transforms">The validated transform definitions.</param>
    /// <param name="main">The ordered keys in the main header.</param>
    /// <param name="tile">The ordered keys in the tile header.</param>
    internal Jpeg2000NonlinearEncodingScope(ReadOnlySpan<Jpeg2000NonlinearTransformSegment> transforms, ReadOnlySpan<ulong> main, ReadOnlySpan<ulong> tile)
    {
        _transforms = transforms;
        _main = main;
        _tile = tile;
        _mainDefault = GetDefault(main);
        _tileDefault = GetDefault(tile);
    }

    /// <summary>Consumes the next component's selected transform using the Annex K precedence rules.</summary>
    /// <param name="component">The next component in codestream order.</param>
    /// <returns>The selected marker, or an inactive marker when none applies.</returns>
    internal Jpeg2000NonlinearityMarker Take(int component)
    {
        var mainIndex = TakeComponent(ref _main, component);
        var tileIndex = TakeComponent(ref _tile, component);
        var index = tileIndex ?? _tileDefault ?? mainIndex ?? _mainDefault;
        return index.HasValue ? Jpeg2000NonlinearityMarker.Borrow(_transforms[index.Value].Payload.Span) : default;
    }

    /// <summary>Gets the component selector in a sort key.</summary>
    /// <param name="key">The ordered transform key.</param>
    /// <returns>The component or all-component selector.</returns>
    private static ushort GetComponent(ulong key) => (ushort)(key >> ComponentShift);

    /// <summary>Gets the all-component marker index when there is a default for the scope.</summary>
    /// <param name="scope">The sorted transforms in one header.</param>
    /// <returns>The default transform index, or null.</returns>
    private static int? GetDefault(ReadOnlySpan<ulong> scope) => !scope.IsEmpty && GetComponent(scope[^1]) == Jpeg2000NonlinearityMarker.AllComponents
        ? (int)scope[^1]
        : null;

    /// <summary>Consumes a marker that selects the component currently being resolved.</summary>
    /// <param name="scope">The transforms not yet visited in this header.</param>
    /// <param name="component">The current component.</param>
    /// <returns>The component transform index, or null.</returns>
    private static int? TakeComponent(ref ReadOnlySpan<ulong> scope, int component)
    {
        if (scope.IsEmpty || GetComponent(scope[0]) != component)
        {
            return null;
        }

        var index = (int)scope[0];
        scope = scope[1..];
        return index;
    }
}
