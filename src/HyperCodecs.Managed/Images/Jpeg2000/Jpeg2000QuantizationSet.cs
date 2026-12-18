// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Views validated component-specific quantizers without copying their marker payloads.</summary>
/// <param name="source">The complete codestream.</param>
/// <param name="settings">The effective tile defaults and component indices.</param>
internal readonly ref struct Jpeg2000QuantizationSet(ReadOnlySpan<byte> source, scoped in Jpeg2000HeaderMain settings)
{
    /// <summary>The original codestream backing the quantizers.</summary>
    private readonly ReadOnlySpan<byte> _source = source;

    /// <summary>The first byte of the effective QCD payload.</summary>
    private readonly int _defaultOffset = settings.QuantizationOffset;

    /// <summary>The effective QCD payload length.</summary>
    private readonly int _defaultLength = settings.QuantizationLength;

    /// <summary>The effective QCC markers.</summary>
    private readonly Jpeg2000ComponentOffsets _components = settings.ComponentQuantization;

    /// <summary>The number of bytes per component index in QCC.</summary>
    private readonly int _indexBytes = settings.ExtendedComponentIndices ? sizeof(ushort) : 1;

    /// <summary>The effective per-component ROI shifts.</summary>
    private readonly Jpeg2000RegionShifts _shifts = settings.RegionShifts;

    /// <summary>Gets whether one band layout applies to every component.</summary>
    internal bool IsShared => _components.IsEmpty && _shifts.IsEmpty;

    /// <summary>Gets whether a zero-plane tag tree needs greater than byte storage.</summary>
    internal bool NeedsWideTrees => _shifts.NeedsWideTrees;

    /// <summary>Gets the implicit region shift for a component.</summary>
    /// <param name="component">A validated component index.</param>
    /// <returns>The shift, or zero when unscaled.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int GetShift(int component) => _shifts.Get(component);

    /// <summary>Gets a component's quantizer payload without the Cqcc field.</summary>
    /// <param name="component">The component index.</param>
    /// <returns>The effective QCD or QCC parameters.</returns>
    internal ReadOnlySpan<byte> Get(int component)
    {
        var offset = _components.Get(component);
        return offset == 0 ? _source.Slice(_defaultOffset, _defaultLength) : Jpeg2000Header.ReadParameter(_source, offset)[_indexBytes..];
    }
}
