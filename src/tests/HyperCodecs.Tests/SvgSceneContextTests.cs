// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests;

/// <summary>Checks bounds on the active work of an SVG scene.</summary>
public sealed class SvgSceneContextTests
{
    /// <summary>Checks that a second active opacity layer cannot exceed the scene's budget.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReserveLayer_ActiveLayersExceedBudget_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const int MaximumLayerBytes = 0x10000000;
        await Assert.That(static () =>
        {
            var scene = new SvgSceneContext(default, []);
            scene.ReserveLayer(MaximumLayerBytes);
            scene.ReserveLayer(1);
        }).Throws<InvalidDataException>();
    }

    /// <summary>Checks that repeated expansion stops after the scene's visit limit.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Visit_ElementBudgetExceeded_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int MaximumElements = 100_000;
        await Assert.That(() =>
        {
            var scene = new SvgSceneContext(default, []);
            for (var element = 0; element <= MaximumElements; element++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                scene.Visit();
            }
        }).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a saved range whose starting position is not in the replayed document.</summary>
    /// <param name="cancellationToken">Cancels the XML read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OpenReference_StartPastEnd_RejectsTheRange(CancellationToken cancellationToken) =>
        await Assert.That(() =>
        {
            var source = """<svg xmlns="http://www.w3.org/2000/svg"/>"""u8.ToArray();
            var scene = new SvgSceneContext(source, []);
            using var cursor = scene.OpenReference(new("rect", 1, 1, default), cancellationToken);
        }).Throws<InvalidDataException>();

    /// <summary>Keeps the reference map available after returning its temporary ancestry storage twice.</summary>
    /// <param name="cancellationToken">Cancels the XML read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DefinitionIndex_DisposeRepeatedly_PreservesEntries(CancellationToken cancellationToken)
    {
        var source = """<svg xmlns="http://www.w3.org/2000/svg" id="root"/>"""u8.ToArray();
        using var cursor = SvgMarkup.Open(source, cancellationToken);
        var index = new SvgDefinitionIndex();
        IDisposable lifetime = index;
        try
        {
            index.Record(cursor);
        }
        finally
        {
            lifetime.Dispose();
        }

        lifetime.Dispose();

        await Assert.That(index.Entries["root"].Start).IsEqualTo(0);
    }
}
