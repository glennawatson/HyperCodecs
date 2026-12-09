// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Tests how the FFV1 configuration record is read and checked.</summary>
public sealed class Ffv1ConfigurationReaderTests
{
    /// <summary>The width and height of the picture the records describe.</summary>
    private const int Side = 64;

    /// <summary>The columns of the test grid.</summary>
    private const int GridColumns = 3;

    /// <summary>The rows of the test grid.</summary>
    private const int GridRows = 2;

    /// <summary>A depth the decoder does not read, below 8 bits.</summary>
    private const int ShallowDepth = 7;

    /// <summary>A depth the decoder does not read, above 16 bits.</summary>
    private const int DeepDepth = 17;

    /// <summary>A depth of more than 8 bits that the decoder reads.</summary>
    private const int WideDepth = 10;

    /// <summary>The number of runs of one value each that make a table of 128 runs.</summary>
    private const int ManyRuns = 128;

    /// <summary>A run longer than the positive half of the table.</summary>
    private const int LongRun = 200;

    /// <summary>A change that takes an initial probability state of 128 to zero.</summary>
    private const int ZeroState = -128;

    /// <summary>A change that takes a probability transition below zero.</summary>
    private const int Underflow = -255;

    /// <summary>The first set count that is too many.</summary>
    private const int TooManySets = 9;

    /// <summary>The widest picture the decoder reads, plus one.</summary>
    private const int TooWide = Ffv1SliceGrid.MaximumDimension + 1;

    /// <summary>A value of a flag that is more than 1.</summary>
    private const int BadFlag = 2;

    /// <summary>The runs that make three values in each table: two runs of one entry, then the rest.</summary>
    private static readonly int[] ThreeValueRuns = [1, 1, (Ffv1RangeStates.StateCount / BadFlag) - BadFlag];

    /// <summary>Checks that a record with default fields gives the grid it holds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_DefaultFields_GivesTheGridAndOneContext()
    {
        var configuration = Read(new() { Columns = GridColumns, Rows = GridRows });
        await Assert.That(configuration.Grid).IsEqualTo(new(GridColumns, GridRows));
        await Assert.That(configuration.Quantizers.Length).IsEqualTo(1);
        await Assert.That(configuration.Quantizers[0].ContextCount).IsEqualTo(1);
        await Assert.That(configuration.CustomTransitions).IsNull();
        await Assert.That(configuration.Rice).IsFalse();
    }

    /// <summary>Checks that the range coder with its own transitions keeps them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_CustomTransitions_KeepsTheTable()
    {
        var configuration = Read(new() { Coder = BadFlag });
        await Assert.That(configuration.CustomTransitions).IsNotNull();
        await Assert.That(configuration.Transitions.Length).IsEqualTo(Ffv1RangeStates.StateCount);
    }

    /// <summary>Checks that a Golomb-Rice record, a chroma record and a wide record are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_RiceChromaAndWideRecords_GiveTheirLayouts()
    {
        var rice = Read(new() { Coder = 0 });
        var chroma = Read(new() { Chroma = true });
        var wide = Read(new() { Depth = WideDepth });
        await Assert.That(rice.Rice).IsTrue();
        await Assert.That(chroma.Chroma).IsTrue();
        await Assert.That(wide.BitsPerSample).IsEqualTo(WideDepth);
    }

    /// <summary>Checks that quantization sets with several runs give several contexts, and that initial states are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SeveralRunsAndInitialStates_GiveSeveralContexts()
    {
        var runs = new Ffv1TestConfiguration { Runs = ThreeValueRuns };
        var contexts = Read(runs).Quantizers[0].ContextCount;
        var configuration = Read(runs with { InitialStates = [new int[contexts * Ffv1RangeStates.SymbolContexts]] });
        await Assert.That(contexts).IsGreaterThan(1);
        await Assert.That(configuration.Quantizers[0].InitialStates).IsNotNull();
        await Assert.That(configuration.Quantizers[0].InitialStates?.Length).IsEqualTo(contexts * Ffv1RangeStates.SymbolContexts);
    }

    /// <summary>Checks that a record the decoder cannot use is refused as not supported.</summary>
    /// <param name="field">The field to damage.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Ffv1UnsupportedField.Version)]
    [Arguments(Ffv1UnsupportedField.MicroVersion)]
    [Arguments(Ffv1UnsupportedField.Coder)]
    [Arguments(Ffv1UnsupportedField.ColorSpace)]
    [Arguments(Ffv1UnsupportedField.ShallowDepth)]
    [Arguments(Ffv1UnsupportedField.DeepDepth)]
    [Arguments(Ffv1UnsupportedField.ExtraPlane)]
    [Arguments(Ffv1UnsupportedField.Subsampling)]
    [Arguments(Ffv1UnsupportedField.RiceWide)]
    public async Task Read_Ffv1UnsupportedField_ThrowsNotSupported(Ffv1UnsupportedField field) =>
        await Assert.That(() => Read(Unsupported(field))).Throws<NotSupportedException>();

    /// <summary>Checks that a record with an invalid field is refused as damaged.</summary>
    /// <param name="field">The field to damage.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Ffv1InvalidField.Columns)]
    [Arguments(Ffv1InvalidField.Rows)]
    [Arguments(Ffv1InvalidField.NoSets)]
    [Arguments(Ffv1InvalidField.TooManySets)]
    [Arguments(Ffv1InvalidField.TooManyContexts)]
    [Arguments(Ffv1InvalidField.LongRun)]
    [Arguments(Ffv1InvalidField.Parity)]
    [Arguments(Ffv1InvalidField.Intra)]
    [Arguments(Ffv1InvalidField.Transition)]
    [Arguments(Ffv1InvalidField.InitialState)]
    public async Task Read_Ffv1InvalidField_ThrowsInvalidData(Ffv1InvalidField field) => await Assert.That(() => Read(Invalid(field))).Throws<InvalidDataException>();

    /// <summary>Checks that a frame size the decoder does not read is refused.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, Side)]
    [Arguments(TooWide, Side)]
    [Arguments(Side, 0)]
    [Arguments(Side, TooWide)]
    public async Task Read_UnsupportedFrameSize_ThrowsNotSupported(int width, int height) =>
        await Assert.That(() => Ffv1ConfigurationReader.Read(new Ffv1TestConfiguration().Build(), width, height)).Throws<NotSupportedException>();

    /// <summary>Checks that a record that is too short or has a bad checksum is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ShortRecordOrBadChecksum_ThrowsInvalidData()
    {
        var record = new Ffv1TestConfiguration().Build();
        record[^1] ^= 1;
        await Assert.That(() => Ffv1ConfigurationReader.Read(record, Side, Side)).Throws<InvalidDataException>();
        await Assert.That(static () => Ffv1ConfigurationReader.Read(new byte[sizeof(uint)], Side, Side)).Throws<InvalidDataException>();
    }

    /// <summary>Reads a record described by its fields.</summary>
    /// <param name="fields">The fields.</param>
    /// <returns>The configuration.</returns>
    private static Ffv1DecodingConfiguration Read(Ffv1TestConfiguration fields) => Ffv1ConfigurationReader.Read(fields.Build(), Side, Side);

    /// <summary>Makes a record with a field the decoder does not support.</summary>
    /// <param name="field">The field.</param>
    /// <returns>The fields.</returns>
    private static Ffv1TestConfiguration Unsupported(Ffv1UnsupportedField field) => field switch
    {
        Ffv1UnsupportedField.Version => new() { Version = BadFlag },
        Ffv1UnsupportedField.MicroVersion => new() { MicroVersion = BadFlag },
        Ffv1UnsupportedField.Coder => new() { Coder = BadFlag + 1 },
        Ffv1UnsupportedField.ColorSpace => new() { ColorSpace = 1 },
        Ffv1UnsupportedField.ShallowDepth => new() { Depth = ShallowDepth },
        Ffv1UnsupportedField.DeepDepth => new() { Depth = DeepDepth },
        Ffv1UnsupportedField.ExtraPlane => new() { ExtraPlane = true },
        Ffv1UnsupportedField.Subsampling => new() { Chroma = true, Horizontal = BadFlag },
        _ => new() { Coder = 0, Depth = WideDepth },
    };

    /// <summary>Makes a record with an invalid field.</summary>
    /// <param name="field">The field.</param>
    /// <returns>The fields.</returns>
    private static Ffv1TestConfiguration Invalid(Ffv1InvalidField field) => field switch
    {
        Ffv1InvalidField.Columns => new() { Columns = Side + 1 },
        Ffv1InvalidField.Rows => new() { Rows = Side + 1 },
        Ffv1InvalidField.NoSets => new() { SetCount = 0 },
        Ffv1InvalidField.TooManySets => new() { SetCount = TooManySets },
        Ffv1InvalidField.TooManyContexts => new() { Runs = [.. Enumerable.Repeat(1, ManyRuns)] },
        Ffv1InvalidField.LongRun => new() { Runs = [LongRun] },
        Ffv1InvalidField.Parity => new() { Parity = BadFlag },
        Ffv1InvalidField.Intra => new() { Intra = BadFlag },
        Ffv1InvalidField.Transition => new() { Coder = BadFlag, TransitionChanges = [Underflow, .. new int[Ffv1RangeStates.StateCount - BadFlag]] },
        _ => new() { InitialStates = [[ZeroState]] },
    };
}
