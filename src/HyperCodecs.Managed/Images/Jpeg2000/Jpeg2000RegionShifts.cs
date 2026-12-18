// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds the Part 1 Maxshift values for one main or tile header (T.800 A.6.3).</summary>
/// <param name="Values">One unsigned shift byte per supported component.</param>
/// <param name="Declared">One bit per component with an RGN marker, including explicit zero shifts.</param>
internal readonly record struct Jpeg2000RegionShifts(Vector256<byte> Values, uint Declared)
{
    /// <summary>Gets the extended table, where a shift is stored as its value plus one.</summary>
    internal Memory<int> Extended { get; init; }

    /// <summary>Gets the inherited main-header shifts for components not declared in this tile.</summary>
    internal ReadOnlyMemory<int> Defaults { get; init; }

    /// <summary>Gets whether an extended declaration requires a wider tag tree.</summary>
    internal bool HasWideShift { get; init; }

    /// <summary>Gets whether all effective components have no magnitude shift.</summary>
    internal bool IsEmpty => Declared == 0 || (Extended.IsEmpty && Values == Vector256<byte>.Zero);

    /// <summary>Gets whether an effective coded bit depth reaches the byte tag tree's known flag.</summary>
    internal bool NeedsWideTrees
    {
        get
        {
            const int MaximumShift = Jpeg2000TagTree.ByteKnown - 1 - Jpeg2000Quantization.MaximumNominalBitPlanes;
            return Extended.IsEmpty ? Declared != 0 && Vector256.GreaterThanAny(Values, Vector256.Create((byte)MaximumShift)) : HasWideShift;
        }
    }

    /// <summary>Gets the shift for a validated component index.</summary>
    /// <param name="component">The component index from SIZ.</param>
    /// <returns>The component's effective shift.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Get(int component)
    {
        if (Extended.IsEmpty)
        {
            return Declared == 0 ? 0 : Values.GetElement(component);
        }

        var value = Extended.Span[component];
        return Math.Max(0, (value != 0 || Defaults.IsEmpty ? value : Defaults.Span[component]) - 1);
    }

    /// <summary>Reads one component's implicit ROI marker.</summary>
    /// <param name="payload">The marker payload, excluding Lrgn.</param>
    /// <param name="components">The number of supported components from SIZ.</param>
    /// <returns>The header settings with the newly declared component.</returns>
    /// <exception cref="InvalidDataException">The marker is malformed, reserved, or duplicated.</exception>
    internal Jpeg2000RegionShifts Add(ReadOnlySpan<byte> payload, int components)
    {
        var width = Jpeg2000ComponentTables.IndexBytes(components);
        if (payload.Length != width + sizeof(ushort) || payload[width] != 0)
        {
            throw new InvalidDataException("Invalid JPEG 2000 region-of-interest marker.");
        }

        var component = Jpeg2000ComponentTables.ReadIndex(payload, width);
        if (component >= components)
        {
            throw new InvalidDataException("Invalid JPEG 2000 region-of-interest component.");
        }

        if (!Extended.IsEmpty)
        {
            return AddExtended(component, payload[^1]);
        }

        var mask = 1U << component;
        if ((Declared & mask) != 0)
        {
            throw new InvalidDataException("Duplicate JPEG 2000 region-of-interest marker.");
        }

        return new(Values.WithElement(component, payload[^1]), Declared | mask);
    }

    /// <summary>Uses main-header shifts only for components with no local declaration.</summary>
    /// <param name="defaults">The main-header shifts.</param>
    /// <returns>The effective shifts for this tile.</returns>
    internal Jpeg2000RegionShifts Inherit(in Jpeg2000RegionShifts defaults)
    {
        if (Declared == 0)
        {
            return defaults;
        }

        if (!Extended.IsEmpty)
        {
            return this with { Defaults = defaults.Extended, HasWideShift = HasWideShift || defaults.HasWideShift };
        }

        var inherited = defaults.Declared & ~Declared;
        var values = Values;
        for (var pending = inherited; pending != 0; pending &= pending - 1)
        {
            var component = BitOperations.TrailingZeroCount(pending);
            values = values.WithElement(component, defaults.Values.GetElement(component));
        }

        return new(values, Declared | inherited);
    }

    /// <summary>Records one shift in the extended table, including explicit zeros.</summary>
    /// <param name="component">The checked component index.</param>
    /// <param name="shift">The declared Maxshift exponent.</param>
    /// <returns>The updated marker index.</returns>
    /// <exception cref="InvalidDataException">The component already declares a shift.</exception>
    private Jpeg2000RegionShifts AddExtended(int component, byte shift)
    {
        if (Extended.Span[component] != 0)
        {
            throw new InvalidDataException("Duplicate JPEG 2000 region-of-interest marker.");
        }

        const int MaximumShift = Jpeg2000TagTree.ByteKnown - 1 - Jpeg2000Quantization.MaximumNominalBitPlanes;
        Extended.Span[component] = shift + 1;
        return this with { Declared = 1, HasWideShift = HasWideShift || shift > MaximumShift };
    }
}
