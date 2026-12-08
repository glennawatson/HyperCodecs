// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks the entries that a predicted short-term reference picture set keeps or drops, and the refusal of an explicit set that is too large.</summary>
public sealed class H265ReferenceSetPredictionTests
{
    /// <summary>The number of earlier entries of the source set.</summary>
    private const int Earlier = 2;

    /// <summary>The number of entries of the source set, and the flag that follows them for the offset itself.</summary>
    private const int Flags = 4;

    /// <summary>The first earlier distance of the source set.</summary>
    private const int FirstEarlier = -1;

    /// <summary>The second earlier distance of the source set.</summary>
    private const int SecondEarlier = -2;

    /// <summary>The later distance of the source set.</summary>
    private const int LaterDistance = 1;

    /// <summary>A bit string of a set with 17 earlier entries and no later entries: ue(17), then ue(0).</summary>
    private static readonly byte[] OversizeBits = [0x09, 0x40];

    /// <summary>Checks which entries are kept for an offset and for each combination of use flags.</summary>
    /// <param name="offset">The offset added to every distance.</param>
    /// <param name="useDelta">Whether the use_delta_flag of every entry is set.</param>
    /// <param name="expectedEarlier">How many earlier entries are kept.</param>
    /// <param name="expectedLater">How many later entries are kept.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(3, true, 0, Flags)]
    [Arguments(-5, true, Flags, 0)]
    [Arguments(0, false, 0, 0)]
    [Arguments(-1, true, 3, 0)]
    public async Task Derive_KeepsOnlyEntriesOnTheRightSideOfThePicture(int offset, bool useDelta, int expectedEarlier, int expectedLater)
    {
        var (earlier, later) = Derive(offset, useDelta);
        await Assert.That(earlier).IsEqualTo(expectedEarlier);
        await Assert.That(later).IsEqualTo(expectedLater);
    }

    /// <summary>Checks that an explicit set with more entries than a decoded picture buffer holds is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ExplicitSetThatIsTooLarge_IsRefused() =>
        await Assert.That(static () => ReadOversize()).Throws<InvalidDataException>();

    /// <summary>Derives a set from a source set of two earlier entries and one later entry.</summary>
    /// <param name="offset">The offset added to every distance.</param>
    /// <param name="useDelta">Whether the use_delta_flag of every entry is set.</param>
    /// <returns>How many earlier and later entries the derived set has.</returns>
    private static (int Earlier, int Later) Derive(int offset, bool useDelta)
    {
        var source = new H265ShortTermReferencePictureSet();
        source.Resize(Earlier, 1);
        source.SetEarlier(0, FirstEarlier, true);
        source.SetEarlier(1, SecondEarlier, true);
        source.SetLater(0, LaterDistance, true);
        bool[] used = [true, true, true, true];
        bool[] flags = [useDelta, useDelta, useDelta, useDelta];
        var target = new H265ShortTermReferencePictureSet();
        new H265ReferencePictureSetPrediction(source, offset, used, flags).Derive(target);
        return (target.EarlierCount, target.LaterCount);
    }

    /// <summary>Reads the explicit set of too many entries.</summary>
    /// <returns>Never returns normally.</returns>
    private static int ReadOversize()
    {
        var reader = new MostSignificantBitReader(OversizeBits);
        H265ShortTermReferencePictureSetReader.Read(ref reader, 0, 1, [], new());
        return 0;
    }
}
