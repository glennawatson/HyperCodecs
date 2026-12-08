// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Wmf.WmfTestFile;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks the record framing, the end record and the rendering work budget.</summary>
public sealed class WmfRecordsTests
{
    /// <summary>The number of vertices in the largest polyline record.</summary>
    private const int MaximumPoints = 0xFFFF;

    /// <summary>The number of large polylines that overrun the smallest work budget.</summary>
    private const int BudgetBreakingRecords = 0x0A;

    /// <summary>A record length in words that is too short to hold its own prefix.</summary>
    private const uint TooShortWords = 0x02;

    /// <summary>A record length in words that is longer than the stream.</summary>
    private const uint TooLongWords = 0x7FFF;

    /// <summary>A function word whose low byte is the end function but whose high byte is not.</summary>
    private const ushort FalseEnd = 0x0100;

    /// <summary>Refuses a stream that stops before a whole end record.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_StreamWithoutEndRecord_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Assemble(0x04, [.. WindowExtent(Side, Side), .. Record(Save), 0, 0]);

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses records whose declared length cannot be right.</summary>
    /// <param name="words">The declared length in words.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TooShortWords)]
    [Arguments(TooLongWords)]
    public async Task Render_RecordLengthOutOfRange_ThrowsInvalidData(uint words, CancellationToken cancellationToken)
    {
        var file = Simple(WithLong(Record(Save), 0, words));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses an end record that carries operands, has a false function, or is followed by more data.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("operands")]
    [Arguments("false-end")]
    [Arguments("trailing")]
    public async Task Render_MalformedEndRecord_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var ending = kind switch
        {
            "operands" => Record(0, 0),
            "false-end" => Record(FalseEnd),
            _ => [.. End(), 0, 0],
        };
        var file = Assemble(0x04, [.. WindowExtent(Side, Side), .. ending]);

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Stops when the token is already canceled.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_CanceledToken_ThrowsOperationCanceled(CancellationToken cancellationToken)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await source.CancelAsync();
        var file = Simple(Pixel(RedColor, 0, 0));

        await Assert.That(() => Render(file, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Refuses a drawing that needs more work than the output size allows.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_DrawingBeyondTheWorkBudget_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var coordinates = new int[MaximumPoints * 0x02];
        Array.Fill(coordinates, 1);
        var records = Enumerable.Repeat(Points(Polyline, coordinates), BudgetBreakingRecords).ToArray();
        var file = Simple(records);

        await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
    }
}
