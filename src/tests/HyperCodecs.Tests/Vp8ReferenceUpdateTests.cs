// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks the VP8 reference update flags, which are read from a boolean-coded partition and decide the motion sign convention.</summary>
public sealed class Vp8ReferenceUpdateTests
{
    /// <summary>The size of the buffer for the coded flags.</summary>
    private const int Capacity = 16;

    /// <summary>The width of a copy selector.</summary>
    private const int CopyBits = 2;

    /// <summary>The wire value of the last reference.</summary>
    private const int LastReference = 1;

    /// <summary>The wire value of the golden reference.</summary>
    private const int GoldenReference = 2;

    /// <summary>The wire value of the alternate reference.</summary>
    private const int AlternateReference = 3;

    /// <summary>The horizontal displacement of the test vector.</summary>
    private const int Horizontal = 3;

    /// <summary>The vertical displacement of the test vector.</summary>
    private const int Vertical = 5;

    /// <summary>The copy selector no stream may use.</summary>
    private const int ReservedCopy = 3;

    /// <summary>Checks that an interframe with explicit copies, both sign biases and refresh flags is read in wire order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_Interframe_ReturnsEveryFlag()
    {
        var update = ReadInterframe(golden: false, alternate: false, copyGolden: 1, copyAlternate: CopyBits);
        await Assert.That(update.RefreshGolden).IsFalse();
        await Assert.That(update.RefreshAlternate).IsFalse();
        await Assert.That(update.CopyGolden).IsEqualTo(1);
        await Assert.That(update.CopyAlternate).IsEqualTo(CopyBits);
        await Assert.That(update.GoldenBias).IsTrue();
        await Assert.That(update.AlternateBias).IsTrue();
        await Assert.That(update.RefreshEntropy).IsTrue();
        await Assert.That(update.RefreshLast).IsTrue();
    }

    /// <summary>Checks that refreshed references carry no copy selectors.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_RefreshedReferences_HaveNoCopySelectors()
    {
        var update = ReadInterframe(golden: true, alternate: true, copyGolden: 0, copyAlternate: 0);
        await Assert.That(update.RefreshGolden && update.RefreshAlternate).IsTrue();
        await Assert.That(update.CopyGolden).IsEqualTo(0);
        await Assert.That(update.CopyAlternate).IsEqualTo(0);
        await Assert.That(update.GoldenBias && update.AlternateBias && update.RefreshEntropy && update.RefreshLast).IsTrue();
    }

    /// <summary>Checks that a keyframe refreshes every reference and reads only the entropy flag.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_Keyframe_RefreshesEveryReference()
    {
        var update = ReadKeyframe(entropy: true);
        await Assert.That(update.RefreshLast && update.RefreshGolden && update.RefreshAlternate).IsTrue();
        await Assert.That(update.RefreshEntropy).IsTrue();
    }

    /// <summary>Checks that the reserved copy selector is refused for either reference.</summary>
    /// <param name="goldenFirst">Whether the golden selector is the reserved one.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Read_ReservedCopySelector_ThrowsInvalidData(bool goldenFirst) => await Assert.That(() => ReadReserved(goldenFirst)).Throws<InvalidDataException>();

    /// <summary>Checks which references reverse the motion direction.</summary>
    /// <param name="reference">The reference.</param>
    /// <param name="goldenBias">The golden bias flag.</param>
    /// <param name="alternateBias">The alternate bias flag.</param>
    /// <param name="expected">Whether the direction is reversed.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LastReference, true, true, false)]
    [Arguments(GoldenReference, true, false, true)]
    [Arguments(GoldenReference, false, true, false)]
    [Arguments(AlternateReference, false, true, true)]
    [Arguments(AlternateReference, true, false, false)]
    public async Task Bias_Reference_FollowsTheSignFlags(int reference, bool goldenBias, bool alternateBias, bool expected)
    {
        var update = new Vp8ReferenceUpdate(true, false, false, 0, 0, goldenBias, alternateBias, false);
        await Assert.That(update.Bias((Vp8Reference)reference)).IsEqualTo(expected);
    }

    /// <summary>Checks that negating a motion vector reverses both axes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Negate_Vector_ReversesBothAxes()
    {
        var negated = new Vp8MotionVector(Horizontal, -Vertical).Negate();
        await Assert.That(negated).IsEqualTo(new(-Horizontal, Vertical));
    }

    /// <summary>Writes and reads an interframe update.</summary>
    /// <param name="golden">The refresh golden flag.</param>
    /// <param name="alternate">The refresh alternate flag.</param>
    /// <param name="copyGolden">The golden copy selector.</param>
    /// <param name="copyAlternate">The alternate copy selector.</param>
    /// <returns>The update that was read.</returns>
    private static Vp8ReferenceUpdate ReadInterframe(bool golden, bool alternate, int copyGolden, int copyAlternate)
    {
        var buffer = new byte[Capacity];
        var writer = new Vp8BoolWriter(buffer);
        writer.Flag(golden);
        writer.Flag(alternate);
        if (!golden)
        {
            writer.Literal(copyGolden, CopyBits);
        }

        if (!alternate)
        {
            writer.Literal(copyAlternate, CopyBits);
        }

        writer.Flag(true);
        writer.Flag(true);
        writer.Flag(true);
        writer.Flag(true);
        _ = writer.Finish();
        var reader = new Vp8Boolean(buffer);
        return Vp8ReferenceUpdate.Read(ref reader, key: false);
    }

    /// <summary>Writes and reads a keyframe update.</summary>
    /// <param name="entropy">The refresh entropy flag.</param>
    /// <returns>The update that was read.</returns>
    private static Vp8ReferenceUpdate ReadKeyframe(bool entropy)
    {
        var buffer = new byte[Capacity];
        var writer = new Vp8BoolWriter(buffer);
        writer.Flag(entropy);
        _ = writer.Finish();
        var reader = new Vp8Boolean(buffer);
        return Vp8ReferenceUpdate.Read(ref reader, key: true);
    }

    /// <summary>Writes and reads an interframe update with a reserved copy selector.</summary>
    /// <param name="goldenFirst">Whether the golden selector is the reserved one.</param>
    /// <returns>Never returns normally.</returns>
    private static Vp8ReferenceUpdate ReadReserved(bool goldenFirst)
    {
        var buffer = new byte[Capacity];
        var writer = new Vp8BoolWriter(buffer);
        writer.Flag(false);
        writer.Flag(false);
        writer.Literal(goldenFirst ? ReservedCopy : 0, CopyBits);
        writer.Literal(goldenFirst ? 0 : ReservedCopy, CopyBits);
        _ = writer.Finish();
        var reader = new Vp8Boolean(buffer);
        return Vp8ReferenceUpdate.Read(ref reader, key: false);
    }
}
