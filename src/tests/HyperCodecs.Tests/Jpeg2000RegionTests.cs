// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the region-of-interest tags, shifts and restoration intervals.</summary>
public sealed class Jpeg2000RegionTests
{
    /// <summary>The tag that marks a region magnitude in a short sample.</summary>
    private const short Tag = 1 << Jpeg2000Quantization.MaximumBitPlanes;

    /// <summary>A small magnitude below the tag.</summary>
    private const short Small = 3;

    /// <summary>The number of samples that fill one vector and leave a scalar tail.</summary>
    private const int Samples = 11;

    /// <summary>The number of samples in the vector part.</summary>
    private const int VectorSamples = 8;

    /// <summary>The offset of the first sample in the scalar tail.</summary>
    private const int Period = 2;

    /// <summary>Gets a component marker whose reserved byte is nonzero.</summary>
    private static ReadOnlySpan<byte> ReservedMarker => [0, 1, 0x5];

    /// <summary>Gets a component marker with a valid reserved byte.</summary>
    private static ReadOnlySpan<byte> ValidMarker => [0, 0, 0x5];

    /// <summary>Restores integer rows with separate region and background intervals.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RestoreRow_IntegerRowWithCoarseBackground_RestoresEachClass()
    {
        short[] source = [Small, -Small, Tag + Small, -(Tag + Small)];
        var target = new int[source.Length];
        var steps = new Jpeg2000RegionSteps(Jpeg2000QuantizationReconstruction.AtPlane(1, false, 1F), Jpeg2000QuantizationReconstruction.AtPlane(0, false, 1F));

        Jpeg2000Region.RestoreRow(source, target, steps);

        await Assert.That(target.AsSpan().SequenceEqual([Small + 1, -Small - 1, Small, -Small])).IsTrue();
    }

    /// <summary>Restores float rows identically in the vector body and the scalar tail.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RestoreRow_FloatRow_MatchesBetweenVectorAndTail()
    {
        var source = new short[Samples];
        for (var index = 0; index < source.Length; index++)
        {
            source[index] = index % Period == 0 ? Small : (short)(Tag + Small);
        }

        var target = new float[Samples];
        var steps = new Jpeg2000RegionSteps(Jpeg2000QuantizationReconstruction.AtPlane(Period, false, 1F), Jpeg2000QuantizationReconstruction.AtPlane(0, false, 1F));

        Jpeg2000Region.RestoreRow(source, target, steps);

        for (var index = 0; index < Samples - VectorSamples; index++)
        {
            await Assert.That(target[VectorSamples + index]).IsEqualTo(target[index]);
        }
    }

    /// <summary>Keeps a nonzero region precision when the packet ends after propagation but below the region.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForPacket_PropagationBelowTheRegion_HasNoRegionThreshold()
    {
        const int Passes = 2;
        const int Planes = 1;
        const int Shift = 5;

        var steps = Jpeg2000RegionSteps.ForPacket(new(0, 0, Passes, Planes), new(Planes, 1F) { RegionShift = Shift });

        await Assert.That(steps.Region.UnrefinedThreshold).IsEqualTo(int.MaxValue);
        await Assert.That(steps.Background.UnrefinedThreshold).IsNotEqualTo(int.MaxValue);
    }

    /// <summary>Treats a shift table as empty only when it declares nothing and holds no extended entry.</summary>
    /// <param name="declared">The declared component mask.</param>
    /// <param name="extended">Whether an extended table is present.</param>
    /// <param name="nonzero">Whether a shift value is present.</param>
    /// <param name="expected">Whether the table is empty.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, false, false, true)]
    [Arguments(1U, false, false, true)]
    [Arguments(1U, true, false, false)]
    [Arguments(1U, false, true, false)]
    public async Task IsEmpty_DeclaredAndExtendedEntries_MustAllBeEmpty(uint declared, bool extended, bool nonzero, bool expected)
    {
        var values = nonzero ? Vector256<byte>.AllBitsSet : default;
        var shifts = new Jpeg2000RegionShifts(values, declared) { Extended = extended ? new int[1] : default };

        await Assert.That(shifts.IsEmpty).IsEqualTo(expected);
    }

    /// <summary>Rejects a marker whose reserved byte is set.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Add_ReservedByteSet_Throws()
    {
        await Assert.That(static () => default(Jpeg2000RegionShifts).Add(ReservedMarker, 1)).Throws<InvalidDataException>();
        await Assert.That(static () => default(Jpeg2000RegionShifts).Add(ValidMarker[..Period], 1)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an out-of-range component and a duplicate declaration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Add_BadComponentOrDuplicate_Throws()
    {
        var first = default(Jpeg2000RegionShifts).Add(ValidMarker, Period);

        await Assert.That(static () => default(Jpeg2000RegionShifts).Add([Period, 0, 0x5], 1)).Throws<InvalidDataException>();
        await Assert.That(() => first.Add(ValidMarker, Period)).Throws<InvalidDataException>();
    }

    /// <summary>Takes shifts of undeclared components from the defaults in a plain table.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Inherit_PlainTable_FillsUndeclaredComponents()
    {
        var own = default(Jpeg2000RegionShifts).Add(ValidMarker, Period);
        var defaults = default(Jpeg2000RegionShifts).Add([1, 0, 0x7], Period);

        var merged = own.Inherit(defaults);

        await Assert.That(merged.Get(1)).IsEqualTo(0x7);
        await Assert.That(merged.Get(0)).IsEqualTo(0x5);
    }

    /// <summary>Remembers a wide shift from either the table or the inherited defaults.</summary>
    /// <param name="own">Whether the tile already has a wide shift.</param>
    /// <param name="inherited">Whether the defaults have a wide shift.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(false, false)]
    public async Task Inherit_ExtendedTable_CombinesTheWideFlags(bool own, bool inherited)
    {
        var shifts = new Jpeg2000RegionShifts(default, 1) { Extended = new int[1], HasWideShift = own };
        var defaults = new Jpeg2000RegionShifts(default, 1) { Extended = new int[1], HasWideShift = inherited };

        await Assert.That(shifts.Inherit(defaults).HasWideShift).IsEqualTo(own || inherited);
    }

    /// <summary>Keeps an earlier wide shift while recording a small one in the extended table.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Add_ExtendedTableWithEarlierWideShift_StaysWide()
    {
        var shifts = new Jpeg2000RegionShifts(default, 1) { Extended = new int[Period], HasWideShift = true };

        var added = shifts.Add(ValidMarker, Period);

        await Assert.That(added.HasWideShift).IsTrue();
    }
}
