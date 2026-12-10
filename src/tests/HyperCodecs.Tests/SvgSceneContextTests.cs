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
            var scene = new SvgSceneContext(default, [], new SvgRenderReads());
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
            var scene = new SvgSceneContext(default, [], new SvgRenderReads());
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
            var scene = new SvgSceneContext(source, [], new SvgRenderReads());
            using var cursor = scene.OpenReference(new("rect", 1, 1, default), cancellationToken);
        }).Throws<InvalidDataException>();

    /// <summary>Accepts only a self-contained rectangle or a group or link wrapping one child as a recipe candidate.</summary>
    /// <param name="name">The element name.</param>
    /// <param name="end">The end position of the element range.</param>
    /// <param name="expected">Whether the target qualifies.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("rect", 0, true)]
    [Arguments("rect", 1, false)]
    [Arguments("g", 1, true)]
    [Arguments("a", 1, true)]
    [Arguments("g", 0, false)]
    [Arguments("circle", 0, false)]
    public async Task ShouldPrepareRectangle_Target_ChecksTheShape(string name, int end, bool expected)
    {
        var scene = new SvgSceneContext(default, [], new SvgRenderReads());

        var prepared = scene.ShouldPrepareRectangle(new(name, 0, end, default));

        await Assert.That(prepared).IsEqualTo(expected);
    }

    /// <summary>Prepares the first target at once and later targets only when they repeat, up to a limit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ShouldPrepareRectangle_Sequence_CachesRepeatedTargets() =>
        await Assert.That(RunRectangleSequence()).IsEqualTo("True|False|False|False|True|False|False");

    /// <summary>Finds saved rectangles only when the viewport and style match.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryGetRectangle_Context_MatchesViewportAndStyle() =>
        await Assert.That(RunRectangleLookup()).IsEqualTo("False|True|False|True|False");

    /// <summary>Refuses to nest references past the slots and reports cycles.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EnterReference_CycleAndDepth_ReportsBoth() =>
        await Assert.That(RunReferences()).IsEqualTo("True|False|True|Throws");

    /// <summary>Keeps the reference map available after returning its temporary ancestry storage twice.</summary>
    /// <param name="cancellationToken">Cancels the XML read.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DefinitionIndex_DisposeRepeatedly_PreservesEntries(CancellationToken cancellationToken)
    {
        var source = """<svg xmlns="http://www.w3.org/2000/svg" id="root"/>"""u8.ToArray();
        using var reads = new SvgRenderReads();
        using var cursor = SvgMarkup.Open(source, reads, cancellationToken);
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

    /// <summary>Plays a sequence of preparation checks and reports each answer.</summary>
    /// <returns>The answers joined with bars.</returns>
    private static string RunRectangleSequence()
    {
        var scene = new SvgSceneContext(default, [], new SvgRenderReads());
        var answers = new List<bool> { scene.ShouldPrepareRectangle(new("rect", 1, 1, default)) };
        scene.SaveRectangle(1, default);
        answers.Add(scene.ShouldPrepareRectangle(new("rect", 1, 1, default)));
        answers.Add(scene.ShouldPrepareRectangle(new("rect", 0x02, 0x02, default)));
        answers.Add(scene.ShouldPrepareRectangle(new("rect", 0x03, 0x03, default)));
        answers.Add(scene.ShouldPrepareRectangle(new("rect", 0x03, 0x03, default)));
        scene.SaveRectangle(0x03, default);
        scene.SaveRectangle(0x03, default);
        answers.Add(scene.ShouldPrepareRectangle(new("rect", 0x03, 0x03, default)));
        for (var start = 100; start < 0x78; start++)
        {
            _ = scene.ShouldPrepareRectangle(new("rect", start, start, default));
            _ = scene.ShouldPrepareRectangle(new("rect", start, start, default));
            scene.SaveRectangle(start, default);
        }

        answers.Add(scene.ShouldPrepareRectangle(new("rect", 0x1F4, 0x1F4, default)));
        return string.Join('|', answers);
    }

    /// <summary>Saves rectangles and looks them up with matching and different contexts.</summary>
    /// <returns>The answers joined with bars.</returns>
    private static string RunRectangleLookup()
    {
        var scene = new SvgSceneContext(default, [], new SvgRenderReads());
        var frame = new SvgFrame(default, new(0, 0, 1, 1), SvgStyle.Initial, null);
        var other = frame with { Viewport = new(0, 0, 0x02, 0x02) };
        var instance = new SvgRectangleInstance(frame.Viewport, frame.Style, frame.Style, default, 0, default, null);
        var answers = new List<bool> { scene.TryGetRectangle(1, frame, out _) };
        scene.SaveRectangle(1, instance);
        scene.SaveRectangle(0x02, instance);
        answers.Add(scene.TryGetRectangle(1, frame, out _));
        answers.Add(scene.TryGetRectangle(1, other, out _));
        answers.Add(scene.TryGetRectangle(0x02, frame, out _));
        answers.Add(scene.TryGetRectangle(0x03, frame, out _));
        return string.Join('|', answers);
    }

    /// <summary>Enters a reference twice and then past the available slots.</summary>
    /// <returns>The outcomes joined with bars.</returns>
    private static string RunReferences()
    {
        var slots = new int[2];
        var scene = new SvgSceneContext(default, slots, new SvgRenderReads());
        var first = scene.EnterReference(0x07);
        var cycle = scene.EnterReference(0x07);
        var second = scene.EnterReference(0x08);
        try
        {
            _ = scene.EnterReference(0x09);
            return $"{first}|{cycle}|{second}|Returns";
        }
        catch (InvalidDataException)
        {
            return $"{first}|{cycle}|{second}|Throws";
        }
    }
}
