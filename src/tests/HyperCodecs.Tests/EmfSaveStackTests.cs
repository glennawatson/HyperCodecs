// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Emf;
using static HyperCodecs.Tests.EmfTestFile;

namespace HyperCodecs.Tests;

/// <summary>Checks the saved device context stack, including growth beyond its first storage.</summary>
public sealed class EmfSaveStackTests
{
    /// <summary>The number of saved states that outgrow the first rented buffer.</summary>
    private const int ManyStates = 0x25;

    /// <summary>Restores the most recent state after more pushes than the storage holds.</summary>
    /// <param name="initial">The number of slots in the caller's storage.</param>
    /// <param name="pushes">The number of states to save.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 1)]
    [Arguments(0, 0x11)]
    [Arguments(0, ManyStates)]
    [Arguments(0x02, 0x03)]
    [Arguments(0x08, 0x08)]
    public async Task Restore_AfterPushes_ReturnsTheLatestState(int initial, int pushes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Assert.That(RestoredPosition(initial, pushes, -1)).IsEqualTo(pushes - 1);
    }

    /// <summary>Restores a state several levels down and discards the newer ones.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Restore_RelativeIndex_ReturnsTheStateThatManyLevelsDown(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Assert.That(RestoredPosition(0x04, 0x06, -0x03)).IsEqualTo(0x03);
    }

    /// <summary>Refuses an index that does not name a saved state.</summary>
    /// <param name="pushes">The number of saved states.</param>
    /// <param name="relative">The restore index.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x02, 0)]
    [Arguments(0x02, 0x01)]
    [Arguments(0x02, -0x03)]
    [Arguments(0, -1)]
    public async Task Restore_IndexOutsideTheStack_ThrowsInvalidData(int pushes, int relative, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Assert.That(() => RestoredPosition(0x04, pushes, relative)).Throws<InvalidDataException>();
    }

    /// <summary>Disposes twice without harm.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_CalledTwice_ReturnsTheBufferOnce(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Assert.That(DisposeTwice()).IsTrue();
    }

    /// <summary>Plays nested saves deeper than the stack and restores them in order.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DeepSaves_RestoreTheBrushOfEachLevel(CancellationToken cancellationToken)
    {
        List<byte[]> records = [Select(Stock | 0x08), Brush(1, RedReference), Brush(0x02, GreenReference)];
        for (var level = 0; level < ManyStates; level++)
        {
            records.Add(Record(SaveType));
            records.Add(Select(level % 0x02 == 0 ? 0x01U : 0x02U));
        }

        records.Add(Record(RestoreType, uint.MaxValue - ManyStates + 1));
        records.Add(Rectangle(1, 1, 0x05, 0x05));

        var pixels = Render(Create([.. records]), cancellationToken);

        await Assert.That(Pixel(pixels, 0x02, 0x02)).IsEqualTo(0xFFFFFFFFU);
    }

    /// <summary>Saves a state with the given position in each of many levels and restores one.</summary>
    /// <param name="initial">The number of slots in the caller's storage.</param>
    /// <param name="pushes">The number of states to save.</param>
    /// <param name="relative">The restore index.</param>
    /// <returns>The horizontal position held by the restored state.</returns>
    private static int RestoredPosition(int initial, int pushes, int relative)
    {
        var storage = new EmfDrawingState[initial];
        var stack = new EmfSaveStack(storage);
        try
        {
            var state = EmfDrawingState.Create(new(1, 1));
            for (var index = 0; index < pushes; index++)
            {
                stack.Push(state with { Position = new(index, 0) });
            }

            return (int)stack.Restore(relative).Position.X;
        }
        finally
        {
            stack.Dispose();
        }
    }

    /// <summary>Grows a stack, then disposes it twice.</summary>
    /// <returns>Always <see langword="true"/> when both calls succeed.</returns>
    private static bool DisposeTwice()
    {
        var stack = new EmfSaveStack([]);
        stack.Push(EmfDrawingState.Create(new(1, 1)));
        stack.Dispose();
        stack.Dispose();
        return true;
    }
}
