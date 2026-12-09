// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Tests the probability models that follow a slice from one packet to the next.</summary>
public sealed class Ffv1SliceContextTests
{
    /// <summary>The most model bytes a decoder keeps: three planes of the largest picture.</summary>
    private const int ModelLimit = Ffv1SliceGrid.MaximumDimension * Ffv1SliceGrid.MaximumDimension * 3;

    /// <summary>The contexts of the test quantization set.</summary>
    private const int Contexts = 3;

    /// <summary>Checks that asking again for models that are already live gives the same bytes without starting them again.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Prepare_ModelsAlreadyLive_KeepsTheirState()
    {
        var context = new Ffv1SliceContext();
        var retained = 0;
        var set = new Ffv1QuantizationSet([], Contexts, null);
        var first = context.Prepare(set, chroma: false, ref retained);
        first[0] = byte.MaxValue;
        var again = context.Prepare(set, chroma: false, ref retained);
        var length = again.Length;
        var firstByte = again[0];
        await Assert.That(length).IsEqualTo(Contexts * Ffv1RangeStates.SymbolContexts);
        await Assert.That(firstByte).IsEqualTo(byte.MaxValue);
        await Assert.That(retained).IsEqualTo(length);
    }

    /// <summary>Checks that models start from the states the set gives, and from the default state when it gives none.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Prepare_SetWithInitialStates_StartsFromThem()
    {
        var states = new byte[Contexts * Ffv1RangeStates.SymbolContexts];
        states.AsSpan().Fill(1);
        var retained = 0;
        var custom = new Ffv1SliceContext().Prepare(new([], Contexts, states), chroma: true, ref retained);
        var plain = new Ffv1SliceContext().Prepare(new([], Contexts, null), chroma: true, ref retained);
        var customFirst = custom[0];
        var plainFirst = plain[0];
        await Assert.That(customFirst).IsEqualTo((byte)1);
        await Assert.That(plainFirst).IsEqualTo(Ffv1RangeStates.Initial);
    }

    /// <summary>Checks that a decoder that already keeps the most it may refuses more models.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Prepare_DecoderAtItsLimit_ThrowsInvalidData() => await Assert.That(static () => Grow()).Throws<InvalidDataException>();

    /// <summary>Asks for models when the decoder is already at its limit.</summary>
    /// <returns>The models.</returns>
    private static int Grow()
    {
        var retained = ModelLimit;
        return new Ffv1SliceContext().Prepare(new([], Contexts, null), chroma: false, ref retained).Length;
    }
}
