// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Wmf.WmfTestFile;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks saved contexts, clipping and the mode records.</summary>
public sealed class WmfPlaybackStateTests
{
    /// <summary>The raster operation that copies the pen color.</summary>
    private const int CopyPen = 0x0D;

    /// <summary>The raster operation that exclusive-ors the pen color.</summary>
    private const int ExclusiveOrPen = 0x07;

    /// <summary>The number of saved levels the player supports.</summary>
    private const int MaximumSaves = 0x40;

    /// <summary>The alternate polygon fill mode.</summary>
    private const int AlternateFill = 0x01;

    /// <summary>The nonzero winding polygon fill mode.</summary>
    private const int WindingFill = 0x02;

    /// <summary>A polygon fill mode that is not defined.</summary>
    private const int UndefinedFill = 0x03;

    /// <summary>The number of operand bytes in a record with a mode and a reserved word.</summary>
    private const int ModeWithReservedWord = 0x02;

    /// <summary>Restores the pen and brush that were selected when the state was saved.</summary>
    /// <param name="level">The restore level operand.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(-1)]
    public async Task Render_RestoredContext_BringsBackTheSavedBrush(int level, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Brush(0, GreenColor),
                Record(Save),
                Brush(0, BlueColor),
                Record(SelectObject, 1),
                Record(Restore, level),
                Pixel(RedColor, 0, 0),
                Shape(Rectangle, 1, 1, 0x04, 0x04)),
            cancellationToken);

        await Assert.That(At(pixels, 0x02, 0x02)).IsEqualTo(WhitePixel);
        await Assert.That(At(pixels, 0, 0)).IsEqualTo(RedPixel);
    }

    /// <summary>Refuses restore levels that were never saved or were already discarded.</summary>
    /// <param name="level">The restore level operand.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(0x02)]
    [Arguments(-0x02)]
    public async Task Render_UnavailableRestoreLevel_ThrowsInvalidData(int level, CancellationToken cancellationToken)
    {
        var file = Simple(Record(Save), Record(Restore, level));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a second restore of the same level.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RestoreTwice_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Simple(Record(Save), Record(Restore, 1), Record(Restore, 1));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses more nested saves than the player keeps.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_TooManyNestedSaves_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var saves = Enumerable.Repeat(Record(Save), MaximumSaves + 1).ToArray();
        var file = Simple(saves);

        await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Accepts exactly as many nested saves as the player keeps.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_MaximumNestedSaves_Succeeds(CancellationToken cancellationToken)
    {
        var file = Simple(Enumerable.Repeat(Record(Save), MaximumSaves).ToArray());

        await Assert.That(Painted(Render(file, cancellationToken))).IsEqualTo(0);
    }

    /// <summary>Refuses save and restore records with the wrong operand size.</summary>
    /// <param name="function">The save or restore function.</param>
    /// <param name="words">The number of operand words.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Save, 1)]
    [Arguments(Restore, 0)]
    [Arguments(Restore, 0x02)]
    public async Task Render_SaveOrRestoreWithWrongOperands_ThrowsInvalidData(ushort function, int words, CancellationToken cancellationToken)
    {
        var file = Simple(Record(Save), Record(function, new int[words]));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Clips later drawing to the intersection of rectangles.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_IntersectedClip_LimitsPixelsAndRectangles(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Shape(IntersectClip, 1, 1, 0x05, 0x05),
                Pixel(RedColor, 0, 0),
                Pixel(RedColor, 0x02, 0x02),
                Pixel(RedColor, 0x05, 0x05),
                Pixel(RedColor, 0x02, 0),
                Pixel(RedColor, 0x02, 0x08)),
            cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(1);
        await Assert.That(At(pixels, 0x02, 0x02)).IsEqualTo(RedPixel);
    }

    /// <summary>Accepts the raster operation that copies the pen color and refuses the others.</summary>
    /// <param name="mode">The raster operation.</param>
    /// <param name="supported">Whether the operation is supported.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CopyPen, true)]
    [Arguments(ExclusiveOrPen, false)]
    public async Task Render_RasterOperation_RequiresCopyPen(int mode, bool supported, CancellationToken cancellationToken)
    {
        var file = Simple(Record(SetRasterOperation, mode));

        if (supported)
        {
            await Assert.That(Painted(Render(file, cancellationToken))).IsEqualTo(0);
        }
        else
        {
            await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Accepts a mode record with or without its reserved word and refuses other sizes.</summary>
    /// <param name="function">The mode function.</param>
    /// <param name="words">The number of operand words.</param>
    /// <param name="valid">Whether the size is accepted.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SetBackgroundMode, 1, true)]
    [Arguments(SetBackgroundMode, ModeWithReservedWord, true)]
    [Arguments(SetBackgroundMode, 0, false)]
    [Arguments(SetBackgroundMode, 0x03, false)]
    [Arguments(SetRasterOperation, 0, false)]
    [Arguments(SetFillMode, 0x03, false)]
    public async Task Render_ModeRecordOperandSize_IsChecked(ushort function, int words, bool valid, CancellationToken cancellationToken)
    {
        var operands = new int[words];
        if (words > 0)
        {
            operands[0] = function == SetRasterOperation ? CopyPen : AlternateFill;
        }

        var file = Simple(Record(function, operands));

        if (valid)
        {
            await Assert.That(Painted(Render(file, cancellationToken))).IsEqualTo(0);
        }
        else
        {
            await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Applies the polygon fill modes and refuses an undefined one.</summary>
    /// <param name="mode">The fill mode.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(AlternateFill)]
    [Arguments(WindingFill)]
    public async Task Render_FillMode_IsAccepted(int mode, CancellationToken cancellationToken)
    {
        var file = Simple(Record(SetFillMode, mode));

        await Assert.That(Painted(Render(file, cancellationToken))).IsEqualTo(0);
    }

    /// <summary>Refuses a fill mode that is not defined.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_UndefinedFillMode_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Simple(Record(SetFillMode, UndefinedFill));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts color records of the right size and refuses the others.</summary>
    /// <param name="function">The color function.</param>
    /// <param name="words">The number of operand words.</param>
    /// <param name="valid">Whether the size is accepted.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SetBackgroundColor, 0x02, true)]
    [Arguments(SetTextColor, 0x02, true)]
    [Arguments(SetBackgroundColor, 1, false)]
    [Arguments(SetTextColor, 0x03, false)]
    public async Task Render_ColorRecordOperandSize_IsChecked(ushort function, int words, bool valid, CancellationToken cancellationToken)
    {
        var file = Simple(Record(function, new int[words]));

        if (valid)
        {
            await Assert.That(Painted(Render(file, cancellationToken))).IsEqualTo(0);
        }
        else
        {
            await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
        }
    }
}
