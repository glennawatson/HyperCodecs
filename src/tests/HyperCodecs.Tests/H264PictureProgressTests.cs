// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks how pictures that decode on other threads tell the pictures that wait for them how far they have got.</summary>
public sealed class H264PictureProgressTests
{
    /// <summary>The width of the test picture in macroblocks.</summary>
    private const int Columns = 2;

    /// <summary>The height of the test picture in macroblocks.</summary>
    private const int Rows = 3;

    /// <summary>The time a waiting thread is given to react.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>Checks that a line is not final until its rows are filtered or the picture is finished, and that waiting for an aborted picture fails.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LinesFinal_IsMetWhenFilteredOrFinished_AndFailsWhenAborted()
    {
        var picture = new H264Picture(Columns, Rows);
        var condition = new H264Picture.LinesFinal(picture, picture.LumaLines - 1);
        await Assert.That(condition.IsMet()).IsFalse();
        picture.FinishDecoding();
        await Assert.That(condition.IsMet()).IsTrue();
        picture.WaitForLines(picture.LumaLines - 1, null);
        var aborted = new H264Picture(Columns, Rows);
        aborted.AbortDecoding();
        await Assert.That(() => new H264Picture.LinesFinal(aborted, 0).IsMet()).Throws<InvalidDataException>();
        await Assert.That(() => aborted.WaitForLines(0, null)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a row is decoded when all its macroblocks are, or the picture is finished, and that waiting for an aborted picture fails.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RowDecoded_IsMetWhenTheRowIsDecodedOrFinished_AndFailsWhenAborted()
    {
        var picture = new H264Picture(Columns, Rows);
        var condition = new H264Picture.RowDecoded(picture, 0);
        await Assert.That(condition.IsMet()).IsFalse();
        await Assert.That(picture.MacroblockDecoded(0)).IsFalse();
        await Assert.That(picture.MacroblockDecoded(1)).IsTrue();
        await Assert.That(condition.IsMet()).IsTrue();
        await Assert.That(new H264Picture.RowDecoded(picture, 1).IsMet()).IsFalse();
        picture.FinishDecoding();
        await Assert.That(new H264Picture.RowDecoded(picture, 1).IsMet()).IsTrue();
        var aborted = new H264Picture(Columns, Rows);
        aborted.AbortDecoding();
        await Assert.That(() => new H264Picture.RowDecoded(aborted, 1).IsMet()).Throws<InvalidDataException>();
        await Assert.That(() => aborted.WaitForDecodedRow(1, null)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a thread waiting for a line or a row goes on when another thread finishes the picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Wait_GoesOnWhenAnotherThreadFinishesThePicture()
    {
        var picture = new H264Picture(Columns, Rows);
        var lines = Task.Run(() => picture.WaitForLines(picture.LumaLines - 1, null));
        var row = Task.Run(() => picture.WaitForDecodedRow(Rows - 1, null));
        picture.FinishDecoding();
        await lines.WaitAsync(Patience);
        await row.WaitAsync(Patience);
        await Assert.That(lines.IsCompletedSuccessfully && row.IsCompletedSuccessfully).IsTrue();
    }

    /// <summary>Checks that a thread waiting for a line fails when another thread aborts the picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Wait_FailsWhenAnotherThreadAbortsThePicture()
    {
        var picture = new H264Picture(Columns, Rows);
        var lines = Task.Run(() => picture.WaitForLines(picture.LumaLines - 1, null));
        picture.AbortDecoding();
        await Assert.That(async () => await lines.WaitAsync(Patience)).Throws<InvalidDataException>();
    }
}
