// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds the native samples, sampling phase and value range of one logical channel for a row.</summary>
[DebuggerDisplay("{Samples.Length} samples, step {Spacing}, maximum {Maximum}")]
internal readonly ref struct Jpeg2000RowChannel
{
    /// <summary>Reference columns covered by one horizontally subsampled pair.</summary>
    private const int PairSpacing = 2;

    /// <summary>The component samples in one row.</summary>
    private readonly Jpeg2000RowSampleStorage _samples;

    /// <summary>The palette values in index order, or empty for a direct channel.</summary>
    private readonly ReadOnlySpan<long> _palette;

    /// <summary>The first reference column.</summary>
    private readonly uint _referenceLeft;

    /// <summary>The first column in component coordinates.</summary>
    private readonly uint _componentLeft;

    /// <summary>The sample to use when no native sample exists at this reduction.</summary>
    private readonly long _emptySample;

    /// <summary>The optional inverse horizontal registration.</summary>
    private readonly Jpeg2000RegistrationAxis _registered;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000RowChannel"/> struct.</summary>
    /// <param name="samples">The native samples for one component row.</param>
    /// <param name="palette">The optional mapped palette column.</param>
    /// <param name="layout">The reduced image layout.</param>
    /// <param name="plane">The component grid.</param>
    /// <param name="precision">The range after mapping.</param>
    /// <param name="registered">The registered horizontal coordinates, or the default native grid.</param>
    private Jpeg2000RowChannel(
        Jpeg2000RowSampleStorage samples,
        ReadOnlySpan<long> palette,
        Jpeg2000PlanarInformation layout,
        scoped in Jpeg2000ComponentPlane plane,
        Jpeg2000SamplePrecision precision,
        Jpeg2000RegistrationAxis registered)
    {
        _samples = samples;
        Spacing = plane.HorizontalSampling;
        Bias = precision.Signed ? 1L << (precision.Bits - 1) : 0;
        Maximum = (1L << precision.Bits) - 1;
        _palette = palette;
        _referenceLeft = layout.Left;
        _componentLeft = plane.Left;
        _emptySample = plane.Precision.Signed ? 0 : 1L << (plane.Precision.Bits - 1);
        _registered = registered;
    }

    /// <summary>Gets the samples for the 32-bit fast paths, or an empty span for wide data.</summary>
    internal ReadOnlySpan<int> Samples => _samples.Narrow;

    /// <summary>Gets the number of reference columns covered by each sample.</summary>
    internal int Spacing { get; }

    /// <summary>Gets whether the row uses explicitly positioned samples.</summary>
    internal bool IsRegistered => _registered.Active;

    /// <summary>Gets the inverse horizontal placement, which may be inactive.</summary>
    internal Jpeg2000RegistrationAxis Registration => _registered;

    /// <summary>Gets whether the horizontal sample period is one output column.</summary>
    internal bool IsUnitSpacing => _registered.Active ? _registered.Interval == _registered.Advance : Spacing == 1;

    /// <summary>Gets the amount added to put signed samples in an unsigned range.</summary>
    internal long Bias { get; }

    /// <summary>Gets the maximum sample after adding the bias.</summary>
    internal long Maximum { get; }

    /// <summary>Gets the source palette in index order, or an empty span for a direct channel.</summary>
    internal ReadOnlySpan<long> Palette => _palette;

    /// <summary>Gets whether the first native sample is aligned with two output columns in an unregistered row.</summary>
    private bool IsNativePair => Spacing == PairSpacing && _referenceLeft == (ulong)_componentLeft * PairSpacing;

    /// <summary>Gets whether the first registered sample is aligned with two output columns.</summary>
    private bool IsRegisteredPair => _registered.Aligned && _registered.Interval == _registered.Advance * PairSpacing;

    /// <summary>Finds a row in the reduced component grid using the SIZ grid and spacing from T.800 A.5.1.</summary>
    /// <param name="layout">The reference grid.</param>
    /// <param name="plane">The selected component grid.</param>
    /// <param name="samples">The buffer holding every native plane.</param>
    /// <param name="palette">The optional mapped palette column.</param>
    /// <param name="precision">The range after palette mapping.</param>
    /// <param name="y">The zero-based image row.</param>
    /// <param name="axes">The optional registered placement of the component.</param>
    /// <returns>The native sample route for the selected row.</returns>
    internal static Jpeg2000RowChannel Create(
        Jpeg2000PlanarInformation layout,
        scoped in Jpeg2000ComponentPlane plane,
        Jpeg2000RowSampleStorage samples,
        ReadOnlySpan<long> palette,
        Jpeg2000SamplePrecision precision,
        int y,
        scoped in Jpeg2000PresentationGridAxes axes)
    {
        if (plane.Size.Width == 0 || plane.Size.Height == 0)
        {
            return new(default, palette, layout, plane, precision, axes.Horizontal);
        }

        var row = axes.Vertical.Active ? axes.Vertical.GetIndex(y, plane.Size.Height) : NativeRow(layout.Top, plane, y);
        return new(samples.Slice(plane.SampleOffset + (row * plane.Size.Width), plane.Size.Width), palette, layout, plane, precision, axes.Horizontal);
    }

    /// <summary>Gets whether native bytes can be read in order without palette mapping or resampling.</summary>
    /// <param name="width">The number of reference columns to read.</param>
    /// <returns>Whether the component has a native byte for each output column.</returns>
    internal bool IsContiguousByte(int width) => Maximum == byte.MaxValue && _palette.IsEmpty && IsContiguous(width);

    /// <summary>Checks for contiguous 32-bit samples without an initial offset.</summary>
    /// <param name="width">The number of reference columns to read.</param>
    /// <returns>Whether no horizontal grid mapping is needed.</returns>
    internal bool IsContiguous(int width) => IsUnitSpacing && Samples.Length >= width && (_registered.Active ? _registered.Aligned : _referenceLeft == _componentLeft);

    /// <summary>Checks whether full-resolution columns are aligned pairs of consecutive subsampled codes.</summary>
    /// <param name="width">The number of reference columns needed.</param>
    /// <returns>Whether the row can duplicate consecutive codes in SIMD without an edge or phase correction.</returns>
    internal bool IsAlignedPair(int width) => Samples.Length > (width - 1) / PairSpacing && (_registered.Active ? IsRegisteredPair : IsNativePair);

    /// <summary>Gets the first native column and the run before the next sample boundary.</summary>
    /// <param name="columns">The number of reference columns in the first run.</param>
    /// <returns>The component-relative sample index, before edge clipping.</returns>
    internal long FirstRun(out int columns)
    {
        var sample = Math.DivRem((long)_referenceLeft, Spacing, out var phase);
        columns = Spacing - (int)phase;
        return sample - _componentLeft;
    }

    /// <summary>Reads the native value and applies CMAP/PCLR index clipping from T.800 I.5.3.5.</summary>
    /// <param name="x">The zero-based image column.</param>
    /// <returns>The native value in the mapped channel's signed or unsigned range.</returns>
    internal long Read(int x)
    {
        var length = _samples.Length;
        var column = _registered.Active && length > 0 ? _registered.GetIndex(x, length) : (((long)_referenceLeft + x) / Spacing) - _componentLeft;
        return ReadSample(column);
    }

    /// <summary>Clips a component-relative column to the sampled edge before applying the palette.</summary>
    /// <param name="column">The component-relative column.</param>
    /// <returns>The mapped signed or unsigned sample.</returns>
    internal long ReadSample(long column)
    {
        var length = _samples.Length;
        var sample = length == 0 ? _emptySample : _samples.Read((int)Math.Clamp(column, 0, length - 1));
        return _palette.IsEmpty ? sample : _palette[(int)Math.Clamp(sample, 0, _palette.Length - 1)];
    }

    /// <summary>Reads an unsigned sample without reducing its precision.</summary>
    /// <param name="x">The zero-based image column.</param>
    /// <returns>The sample as a magnitude from zero to <see cref="Maximum"/>.</returns>
    internal ulong Magnitude(int x) => (ulong)Math.Clamp(Read(x) + Bias, 0, Maximum);

    /// <summary>Finds the native row without applying a presentation transform.</summary>
    /// <param name="top">The first reduced reference row.</param>
    /// <param name="plane">The native component grid.</param>
    /// <param name="y">The zero-based reference row.</param>
    /// <returns>The native row index with edge extension.</returns>
    private static int NativeRow(uint top, in Jpeg2000ComponentPlane plane, int y) =>
        (int)Math.Clamp((((long)top + y) / plane.VerticalSampling) - plane.Top, 0, plane.Size.Height - 1);
}
