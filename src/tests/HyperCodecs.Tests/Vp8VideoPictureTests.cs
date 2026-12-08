// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks the VP8 reference slots: which picture each reference points to after refreshes and copies.</summary>
public sealed class Vp8VideoPictureTests
{
    /// <summary>The side of the picture.</summary>
    private const int Side = 16;

    /// <summary>The marker written into the first reference.</summary>
    private const byte FirstMarker = 10;

    /// <summary>The marker written into the second reference.</summary>
    private const byte SecondMarker = 20;

    /// <summary>The marker written into the third reference.</summary>
    private const byte ThirdMarker = 30;

    /// <summary>The marker written into the picture being committed.</summary>
    private const byte NewMarker = 40;

    /// <summary>The copy selector for the last reference.</summary>
    private const int CopyLast = 1;

    /// <summary>The copy selector for the other long-term reference.</summary>
    private const int CopyOther = 2;

    /// <summary>Checks every golden and alternate copy combination against the order the specification applies them in.</summary>
    /// <param name="copyGolden">The golden copy selector.</param>
    /// <param name="copyAlternate">The alternate copy selector.</param>
    /// <param name="golden">The marker the golden reference must show afterwards.</param>
    /// <param name="alternate">The marker the alternate reference must show afterwards.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0, SecondMarker, ThirdMarker)]
    [Arguments(CopyLast, 0, FirstMarker, ThirdMarker)]
    [Arguments(CopyOther, 0, ThirdMarker, ThirdMarker)]
    [Arguments(0, CopyLast, SecondMarker, FirstMarker)]
    [Arguments(0, CopyOther, SecondMarker, SecondMarker)]
    [Arguments(CopyOther, CopyLast, FirstMarker, FirstMarker)]
    public async Task Commit_Copies_AreAppliedBeforeRefreshes(int copyGolden, int copyAlternate, byte golden, byte alternate)
    {
        var picture = ThreeDistinctReferences();
        var slot = picture.Begin(key: false);
        Mark(picture, slot, NewMarker);
        picture.Commit(slot, new(false, false, false, copyGolden, copyAlternate, false, false, false));
        await Assert.That(Marker(picture, Vp8Reference.Last)).IsEqualTo(FirstMarker);
        await Assert.That(Marker(picture, Vp8Reference.Golden)).IsEqualTo(golden);
        await Assert.That(Marker(picture, Vp8Reference.Alternate)).IsEqualTo(alternate);
    }

    /// <summary>Checks that refresh flags point the references at the new picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Commit_Refreshes_PointAtTheNewPicture()
    {
        var picture = ThreeDistinctReferences();
        var slot = picture.Begin(key: false);
        Mark(picture, slot, NewMarker);
        picture.Commit(slot, new(true, true, true, 0, 0, false, false, false));
        await Assert.That(Marker(picture, Vp8Reference.Last)).IsEqualTo(NewMarker);
        await Assert.That(Marker(picture, Vp8Reference.Golden)).IsEqualTo(NewMarker);
        await Assert.That(Marker(picture, Vp8Reference.Alternate)).IsEqualTo(NewMarker);
    }

    /// <summary>Checks that predictive decoding without an earlier keyframe is refused and that a reset forgets the references.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Begin_WithoutReference_ThrowsInvalidData()
    {
        var picture = new Vp8VideoPicture(Side, Side);
        await Assert.That(() => picture.Begin(key: false)).Throws<InvalidDataException>();
        var slot = picture.Begin(key: true);
        picture.Commit(slot, new(true, true, true, 0, 0, false, false, false));
        await Assert.That(picture.HasReference).IsTrue();
        picture.Reset();
        await Assert.That(picture.HasReference).IsFalse();
        picture.Release();
    }

    /// <summary>Makes last, golden and alternate point at three pictures with different markers.</summary>
    /// <returns>The picture state.</returns>
    private static Vp8VideoPicture ThreeDistinctReferences()
    {
        var picture = new Vp8VideoPicture(Side, Side);
        var first = picture.Begin(key: true);
        Mark(picture, first, FirstMarker);
        picture.Commit(first, new(true, true, true, 0, 0, false, false, false));
        var second = picture.Begin(key: false);
        Mark(picture, second, SecondMarker);
        picture.Commit(second, new(false, true, false, 0, 0, false, false, false));
        var third = picture.Begin(key: false);
        Mark(picture, third, ThirdMarker);
        picture.Commit(third, new(false, false, true, 0, 0, false, false, false));
        return picture;
    }

    /// <summary>Writes a marker into the first luma sample of a slot.</summary>
    /// <param name="picture">The picture state.</param>
    /// <param name="slot">The slot.</param>
    /// <param name="marker">The marker.</param>
    private static void Mark(Vp8VideoPicture picture, int slot, byte marker) => picture.Planes(slot).Luma[0] = marker;

    /// <summary>Reads the marker of the slot a reference points to.</summary>
    /// <param name="picture">The picture state.</param>
    /// <param name="reference">The reference.</param>
    /// <returns>The marker.</returns>
    private static byte Marker(Vp8VideoPicture picture, Vp8Reference reference) => picture.Reference(reference).Luma[0];
}
