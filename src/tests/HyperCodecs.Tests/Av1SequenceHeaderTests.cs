// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Av1;

namespace HyperCodecs.Tests;

/// <summary>Checks that the AV1 sequence header reader accepts every legal option of the supported subset and rejects each damaged or unsupported one.</summary>
public sealed class Av1SequenceHeaderTests
{
    /// <summary>The coded side of the sequence the builder writes.</summary>
    private const int Side = 16;

    /// <summary>The superblock width of a sequence that does not ask for large superblocks.</summary>
    private const int SmallSuperblock = 64;

    /// <summary>The superblock width of a sequence that asks for large superblocks.</summary>
    private const int LargeSuperblock = 128;

    /// <summary>The number of header bytes kept by the truncated header.</summary>
    private const int CutLength = 3;

    /// <summary>The order hint width the builder writes when order hints are on.</summary>
    private const int OrderBits = 2;

    /// <summary>The level that carries a tier bit.</summary>
    private const uint TieredLevel = 9;

    /// <summary>The number of leading zero bits of the shortest interval code that is too long.</summary>
    private const int TooManyZeros = 32;

    /// <summary>The number of leading zero bits of a valid interval code.</summary>
    private const int ValidZeros = 3;

    /// <summary>A nonzero count of operating points or layer bits.</summary>
    private const uint Extra = 1;

    /// <summary>The value of the fixed screen content setting that turns the tools on.</summary>
    private const int SelectPerFrame = 2;

    /// <summary>Checks the fields of the default sequence.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_DefaultSequence_ReturnsTheCodedFields(CancellationToken cancellationToken)
    {
        var sequence = Av1SequenceHeader.Read(new Av1TestSequenceHeader().Build(), cancellationToken);
        await Assert.That(sequence.Size.Width).IsEqualTo(Side);
        await Assert.That(sequence.Size.Height).IsEqualTo(Side);
        await Assert.That(sequence.Superblock).IsEqualTo(SmallSuperblock);
        await Assert.That(sequence.OrderBits).IsEqualTo(0);
        await Assert.That(sequence.ScreenTools).IsEqualTo(SelectPerFrame);
        await Assert.That(sequence.IntegerMotion).IsEqualTo(SelectPerFrame);
        await Assert.That(sequence.Tools).IsEqualTo(Av1VideoTools.None);
        await Assert.That(sequence.Reduced).IsFalse();
        await Assert.That(sequence.FullRange).IsFalse();
    }

    /// <summary>Checks a sequence that uses every optional field the reader can skip.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_OptionalFields_AreSkippedAndReported(CancellationToken cancellationToken)
    {
        var header = new Av1TestSequenceHeader
        {
            Timing = true,
            EqualPicture = true,
            IntervalZeros = ValidZeros,
            DisplayDelay = true,
            OperatingDisplayDelay = true,
            Level = TieredLevel,
            LargeSuperblock = true,
            FilterIntra = true,
            OrderHint = true,
            ScreenPerFrame = false,
            ScreenValue = true,
            IntegerPerFrame = false,
            IntegerValue = true,
            ColorDescription = true,
            FullRange = true,
        };
        var sequence = Av1SequenceHeader.Read(header.Build(), cancellationToken);
        await Assert.That(sequence.Superblock).IsEqualTo(LargeSuperblock);
        await Assert.That((sequence.Tools & Av1VideoTools.FilterIntra) != 0).IsTrue();
        await Assert.That(sequence.OrderBits).IsEqualTo(OrderBits);
        await Assert.That(sequence.ScreenTools).IsEqualTo(1);
        await Assert.That(sequence.IntegerMotion).IsEqualTo(1);
        await Assert.That(sequence.FullRange).IsTrue();
    }

    /// <summary>Checks that fixed screen tools turned off leave integer motion to the frame.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ScreenToolsOff_LeavesIntegerMotionPerFrame(CancellationToken cancellationToken)
    {
        var sequence = Av1SequenceHeader.Read(new Av1TestSequenceHeader { ScreenPerFrame = false }.Build(), cancellationToken);
        await Assert.That(sequence.ScreenTools).IsEqualTo(0);
        await Assert.That(sequence.IntegerMotion).IsEqualTo(SelectPerFrame);
    }

    /// <summary>Checks a reduced still picture header and that a reduced header that is not a still picture is refused.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ReducedHeader_RequiresAStillPicture(CancellationToken cancellationToken)
    {
        var sequence = Av1SequenceHeader.Read(new Av1TestSequenceHeader { Reduced = true, Still = true }.Build(), cancellationToken);
        await Assert.That(sequence.Reduced).IsTrue();
        await Assert.That(sequence.Still).IsTrue();
        var notStill = new Av1TestSequenceHeader { Reduced = true }.Build();
        await Assert.That(() => Av1SequenceHeader.Read(notStill, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that features outside the supported subset are refused as unsupported.</summary>
    /// <param name="feature">The feature that is switched on.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("profile")]
    [Arguments("decoder-model")]
    [Arguments("operating-points")]
    [Arguments("layers")]
    [Arguments("frame-ids")]
    [Arguments("high-bit-depth")]
    [Arguments("color")]
    [Arguments("film-grain")]
    public async Task Read_UnsupportedFeature_ThrowsNotSupported(string feature, CancellationToken cancellationToken)
    {
        var payload = feature switch
        {
            "profile" => new Av1TestSequenceHeader { Profile = Extra }.Build(),
            "decoder-model" => new Av1TestSequenceHeader { Timing = true, DecoderModel = true }.Build(),
            "operating-points" => new Av1TestSequenceHeader { OperatingPoints = Extra }.Build(),
            "layers" => new Av1TestSequenceHeader { Layers = Extra }.Build(),
            "frame-ids" => new Av1TestSequenceHeader { FrameIds = true }.Build(),
            "high-bit-depth" => new Av1TestSequenceHeader { HighBitDepth = true }.Build(),
            "color" => new Av1TestSequenceHeader { Monochrome = false }.Build(),
            _ => new Av1TestSequenceHeader { FilmGrain = true }.Build(),
        };
        await Assert.That(() => Av1SequenceHeader.Read(payload, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a zero clock, an interval code that is too long, missing trailing bits and nonzero padding are refused as damage.</summary>
    /// <param name="damage">The damage to the header.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("ticks")]
    [Arguments("scale")]
    [Arguments("interval")]
    [Arguments("trailing-bit")]
    [Arguments("padding")]
    public async Task Read_DamagedHeader_ThrowsInvalidData(string damage, CancellationToken cancellationToken)
    {
        var payload = damage switch
        {
            "ticks" => new Av1TestSequenceHeader { Timing = true, Ticks = 0 }.Build(),
            "scale" => new Av1TestSequenceHeader { Timing = true, Scale = 0 }.Build(),
            "interval" => new Av1TestSequenceHeader { Timing = true, EqualPicture = true, IntervalZeros = TooManyZeros }.Build(),
            "trailing-bit" => new Av1TestSequenceHeader { OmitTrailingBit = true }.Build(),
            _ => new Av1TestSequenceHeader { DirtyPadding = true }.Build(),
        };
        await Assert.That(() => Av1SequenceHeader.Read(payload, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a header cut off in the middle is refused.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TruncatedHeader_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var payload = new Av1TestSequenceHeader().Build();
        var cut = payload.AsSpan(0, CutLength).ToArray();
        await Assert.That(() => Av1SequenceHeader.Read(cut, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a cancelled token stops parsing before any bytes are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_CancelledToken_ThrowsOperationCanceled()
    {
        var payload = new Av1TestSequenceHeader().Build();
        await Assert.That(() => Av1SequenceHeader.Read(payload, new(true))).Throws<OperationCanceledException>();
    }
}
