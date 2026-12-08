// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks that the H.265 slice segment header reader follows every field of the syntax and refuses damaged headers.</summary>
public sealed class H265SliceHeaderReaderTests
{
    /// <summary>The NAL unit type of an instantaneous decoding refresh picture.</summary>
    private const int Refresh = 20;

    /// <summary>The NAL unit type of an ordinary reference picture.</summary>
    private const int Trailing = 1;

    /// <summary>The NAL unit type of a clean random access picture.</summary>
    private const int RandomAccess = 21;

    /// <summary>The address of the second segment of a picture.</summary>
    private const int SecondAddress = 5;

    /// <summary>The number of entry points the tiled headers write.</summary>
    private const int Entries = 3;

    /// <summary>More entry points than a header may list.</summary>
    private const int TooManyEntries = 5_000;

    /// <summary>The number of extension bytes the headers with an extension write.</summary>
    private const int Extension = 2;

    /// <summary>The number of extra slice header bits the headers with some write.</summary>
    private const int ExtraBits = 3;

    /// <summary>The longest list a header may ask for, less one, plus one.</summary>
    private const int TooLongList = 15;

    /// <summary>More long-term pictures than a header may list.</summary>
    private const int TooManyLongTerm = 33;

    /// <summary>A denominator beyond the range.</summary>
    private const int BadDenominator = 8;

    /// <summary>Gets the number of short-term sets of the sequence parameter sets with several.</summary>
    private const int ManySets = 3;

    /// <summary>Checks an instantaneous decoding refresh slice.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_RefreshSlice_GivesTheSegment()
    {
        var sequence = new H265TestSequenceParameterSet();
        var picture = new H265TestPictureParameterSet { OutputFlagPresent = true, ExtraSliceBits = ExtraBits };
        var written = new H265TestSliceHeader(sequence, picture) { Refresh = true, RandomAccess = true, SharedSet = -1 };
        var bytes = written.Build();
        var header = Read(sequence, picture, written, Refresh);
        await Assert.That(header.Segment.First).IsTrue();
        await Assert.That(header.SliceType).IsEqualTo(H265TestSliceHeader.IntraType);
        await Assert.That(header.Segment.DataOffset).IsEqualTo(bytes.Length);
    }

    /// <summary>Checks that a clean random access slice carries the no-output flag and that colour planes are skipped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_RandomAccessSliceOfSeparatePlanes_SkipsThePlane()
    {
        var sequence = new H265TestSequenceParameterSet { ChromaFormat = ManySets, SeparatePlanes = true };
        var picture = new H265TestPictureParameterSet();
        var written = new H265TestSliceHeader(sequence, picture) { RandomAccess = true, SharedSet = -1 };
        var header = Read(sequence, picture, written, RandomAccess);
        await Assert.That(header.Segment.NoOutputOfPriorPictures).IsFalse();
    }

    /// <summary>Checks a P slice that picks one of several short-term sets, and that an index beyond them is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PredictedSlice_PicksAShortTermSet()
    {
        var sequence = new H265TestSequenceParameterSet { ShortTermSets = [OneBefore(), OneBefore(), OneBefore()], TemporalMotion = true, SampleAdaptiveOffset = true };
        var picture = new H265TestPictureParameterSet();
        var written = new H265TestSliceHeader(sequence, picture) { SliceType = H265TestSliceHeader.PredictedType, SharedSet = 1, SampleAdaptiveOffset = true };
        var header = Read(sequence, picture, written, Trailing);
        await Assert.That(header.ShortTerm.Count).IsEqualTo(1);
        await Assert.That(header.SampleAdaptiveOffsetLuma).IsTrue();
        var beyond = new H265TestSliceHeader(sequence, picture) { SliceType = H265TestSliceHeader.PredictedType, SharedSet = ManySets };
        await Assert.That(() => Read(sequence, picture, beyond, Trailing)).Throws<InvalidDataException>();
    }

    /// <summary>Checks a slice that codes its own short-term set, which may be predicted from one of the sequence parameter set.</summary>
    /// <param name="predicted">Whether the set in the header is predicted.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Read_PredictedSlice_CodesItsOwnShortTermSet(bool predicted)
    {
        var sequence = new H265TestSequenceParameterSet { ShortTermSets = [OneBefore()] };
        var picture = new H265TestPictureParameterSet();
        var own = predicted
            ? new H265TestReferencePictureSet { Predicted = true, Used = [true, true], UseDelta = [false, false] }
            : OneBefore();
        var written = new H265TestSliceHeader(sequence, picture) { SliceType = H265TestSliceHeader.PredictedType, SharedSet = -1, OwnSet = own };
        var header = Read(sequence, picture, written, Trailing);
        await Assert.That(header.ShortTerm.HeaderBits > 0).IsTrue();
    }

    /// <summary>Checks long-term pictures taken from the sequence parameter set and coded in the header.</summary>
    /// <param name="highBits">Whether the pictures carry the high bits of their order counts.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Read_LongTermPictures_AreListed(bool highBits)
    {
        var sequence = new H265TestSequenceParameterSet { LongTerm = true, LongTermCandidates = Extension };
        var picture = new H265TestPictureParameterSet();
        var written = new H265TestSliceHeader(sequence, picture)
        {
            SliceType = H265TestSliceHeader.PredictedType,
            SharedSet = -1,
            LongTermFromSequence = 1,
            LongTermInHeader = Extension,
            LongTermHighBits = highBits,
        };
        var header = Read(sequence, picture, written, Trailing);
        await Assert.That(header.LongTerm.Length).IsEqualTo(Extension + 1);
        await Assert.That(header.LongTerm[Extension].MostSignificantBitsPresent).IsEqualTo(highBits);
    }

    /// <summary>Checks a sequence parameter set with long-term pictures but no candidates, and that naming too many candidates is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_LongTermWithoutCandidatesOrWithTooMany_IsHandled()
    {
        var none = new H265TestSequenceParameterSet { LongTerm = true };
        var picture = new H265TestPictureParameterSet();
        var written = new H265TestSliceHeader(none, picture) { SliceType = H265TestSliceHeader.PredictedType, SharedSet = -1, LongTermInHeader = 1 };
        await Assert.That(Read(none, picture, written, Trailing).LongTerm.Length).IsEqualTo(1);
        var some = new H265TestSequenceParameterSet { LongTerm = true, LongTermCandidates = 1 };
        var tooMany = new H265TestSliceHeader(some, picture) { SliceType = H265TestSliceHeader.PredictedType, SharedSet = -1, LongTermFromSequence = Extension };
        await Assert.That(() => Read(some, picture, tooMany, Trailing)).Throws<InvalidDataException>();
        var overall = new H265TestSliceHeader(none, picture) { SliceType = H265TestSliceHeader.PredictedType, SharedSet = -1, LongTermInHeader = TooManyLongTerm };
        await Assert.That(() => Read(none, picture, overall, Trailing)).Throws<InvalidDataException>();
    }

    /// <summary>Checks B slices: list overrides, modification, collocated picture choices and weights.</summary>
    /// <param name="fromListZero">Whether the collocated picture comes from list 0.</param>
    /// <param name="modify">Whether the lists are modified.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task Read_BidirectionalSlice_ReadsListsAndWeights(bool fromListZero, bool modify)
    {
        var sequence = new H265TestSequenceParameterSet { ShortTermSets = [TwoBefore()], TemporalMotion = true };
        var picture = new H265TestPictureParameterSet { ListsModification = true, CabacInitialization = true, WeightedBidirectional = true };
        var written = new H265TestSliceHeader(sequence, picture)
        {
            SliceType = H265TestSliceHeader.BidirectionalType,
            OverrideReferences = true,
            ListZeroMinus1 = 1,
            ListOneMinus1 = 1,
            ListZeroLength = Extension,
            ListOneLength = Extension,
            TotalCurrent = Extension,
            ModifyListZero = modify,
            ModifyListOne = modify,
            CollocatedFromListZero = fromListZero,
            Weights = true,
            WeightLuma = true,
            WeightChroma = true,
        };
        var header = Read(sequence, picture, written, Trailing);
        await Assert.That(header.References.NumberReferenceIndexL0).IsEqualTo(Extension);
        await Assert.That(header.References.HasModificationL0).IsEqualTo(modify);
        await Assert.That(header.HasWeights).IsTrue();
    }

    /// <summary>Checks weighted P slices of a monochrome picture and that a denominator out of range is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_WeightedPredictedSlice_HandlesMonochromeAndBadDenominators()
    {
        var sequence = new H265TestSequenceParameterSet { ChromaFormat = 0, ShortTermSets = [OneBefore()] };
        var picture = new H265TestPictureParameterSet { WeightedPrediction = true };
        var written = new H265TestSliceHeader(sequence, picture) { SliceType = H265TestSliceHeader.PredictedType, Weights = true, WeightLuma = true };
        await Assert.That(Read(sequence, picture, written, Trailing).HasWeights).IsTrue();
        var bad = new H265TestSliceHeader(sequence, picture) { SliceType = H265TestSliceHeader.PredictedType, Weights = true, LumaDenominator = BadDenominator };
        await Assert.That(() => Read(sequence, picture, bad, Trailing)).Throws<InvalidDataException>();
        var color = new H265TestSequenceParameterSet { ShortTermSets = [OneBefore()] };
        var above = new H265TestSliceHeader(color, picture) { SliceType = H265TestSliceHeader.PredictedType, Weights = true, LumaDenominator = BadDenominator - 1, ChromaDenominatorDelta = 1 };
        await Assert.That(() => Read(color, picture, above, Trailing)).Throws<InvalidDataException>();
        var below = new H265TestSliceHeader(color, picture) { SliceType = H265TestSliceHeader.PredictedType, Weights = true, ChromaDenominatorDelta = -1 };
        await Assert.That(() => Read(color, picture, below, Trailing)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a collocated picture or a long-term candidate that is not in its list is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_IndexesOutsideTheirLists_ThrowInvalidData()
    {
        var sequence = new H265TestSequenceParameterSet { ShortTermSets = [TwoBefore()], TemporalMotion = true, LongTerm = true, LongTermCandidates = ManySets };
        var picture = new H265TestPictureParameterSet();
        var collocated = new H265TestSliceHeader(sequence, picture)
        {
            SliceType = H265TestSliceHeader.PredictedType,
            OverrideReferences = true,
            ListZeroMinus1 = 1,
            ListZeroLength = Extension,
            CollocatedIndex = Extension,
        };
        await Assert.That(() => Read(sequence, picture, collocated, Trailing)).Throws<InvalidDataException>();
        var candidate = new H265TestSliceHeader(sequence, picture) { SliceType = H265TestSliceHeader.PredictedType, LongTermFromSequence = 1, LongTermIndex = ManySets };
        await Assert.That(() => Read(sequence, picture, candidate, Trailing)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a short-term set in a header that is predicted from a set before the first is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PredictedSetBeforeTheFirst_ThrowsInvalidData()
    {
        var sequence = new H265TestSequenceParameterSet { ShortTermSets = [OneBefore()] };
        var picture = new H265TestPictureParameterSet();
        var own = new H265TestReferencePictureSet { Predicted = true, DeltaIndexMinus1 = TooLongList };
        var written = new H265TestSliceHeader(sequence, picture) { SliceType = H265TestSliceHeader.PredictedType, SharedSet = -1, OwnSet = own };
        await Assert.That(() => Read(sequence, picture, written, Trailing)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a list that is too long is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TooLongList_ThrowsInvalidData()
    {
        var sequence = new H265TestSequenceParameterSet { ShortTermSets = [OneBefore()] };
        var picture = new H265TestPictureParameterSet();
        var written = new H265TestSliceHeader(sequence, picture) { SliceType = H265TestSliceHeader.PredictedType, OverrideReferences = true, ListZeroMinus1 = TooLongList };
        await Assert.That(() => Read(sequence, picture, written, Trailing)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the quantiser and deblocking settings of a slice.</summary>
    /// <param name="disable">Whether the override turns deblocking off.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Read_FilterSettings_ReadsOverridesAndOffsets(bool disable)
    {
        var sequence = new H265TestSequenceParameterSet { SampleAdaptiveOffset = true };
        var picture = new H265TestPictureParameterSet
        {
            SliceChromaOffsets = true,
            DeblockingControl = true,
            DeblockingOverride = true,
            FilterAcrossSlices = true,
            Extension = true,
            RangeExtension = true,
            OffsetListLength = 1,
        };
        var written = new H265TestSliceHeader(sequence, picture)
        {
            Refresh = true,
            SharedSet = -1,
            OverrideDeblocking = true,
            DisableDeblocking = disable,
            FilterAcrossSlices = true,
            ChromaOffsetFromList = true,
            SampleAdaptiveOffset = true,
        };
        var header = Read(sequence, picture, written, Refresh);
        await Assert.That(header.Deblocking.Disabled).IsEqualTo(disable);
        await Assert.That(header.Quantization.CodingUnitChromaQuantiserOffsetEnabled).IsTrue();
    }

    /// <summary>Checks that a set that turns deblocking off and has no sample adaptive offset does not carry the across slices flag.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_DeblockingOffWithoutOffsetFilter_SkipsTheAcrossFlag()
    {
        var sequence = new H265TestSequenceParameterSet();
        var picture = new H265TestPictureParameterSet { DeblockingControl = true, DeblockingDisabled = true, FilterAcrossSlices = true };
        var written = new H265TestSliceHeader(sequence, picture) { SharedSet = -1, Refresh = true };
        await Assert.That(Read(sequence, picture, written, Refresh).Deblocking.Disabled).IsTrue();
    }

    /// <summary>Checks entry points, the header extension and that too many entry points are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EntryPointsAndExtension_AreSkipped()
    {
        var sequence = new H265TestSequenceParameterSet();
        var picture = new H265TestPictureParameterSet { Tiles = true, SliceHeaderExtension = true };
        var written = new H265TestSliceHeader(sequence, picture) { Refresh = true, SharedSet = -1, EntryPoints = Entries, ExtensionBytes = Extension };
        var header = Read(sequence, picture, written, Refresh);
        await Assert.That(header.Segment.EntryPointList.Count).IsEqualTo(Entries);
        var none = new H265TestSliceHeader(sequence, picture) { Refresh = true, SharedSet = -1 };
        await Assert.That(Read(sequence, picture, none, Refresh).Segment.EntryPointList.Count).IsEqualTo(0);
        var tooMany = new H265TestSliceHeader(sequence, picture) { Refresh = true, SharedSet = -1, EntryPoints = TooManyEntries };
        await Assert.That(() => Read(sequence, picture, tooMany, Refresh)).Throws<InvalidDataException>();
    }

    /// <summary>Checks later and dependent segments of a picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_LaterSegments_ContinueTheSlice()
    {
        var sequence = new H265TestSequenceParameterSet();
        var picture = new H265TestPictureParameterSet { DependentSlices = true };
        var first = new H265TestSliceHeader(sequence, picture) { Refresh = true, SharedSet = -1 };
        var previous = Read(sequence, picture, first, Refresh);
        var dependent = new H265TestSliceHeader(sequence, picture) { Refresh = true, First = false, Dependent = true, Address = SecondAddress };
        var header = Read(sequence, picture, dependent, Refresh, previous);
        await Assert.That(header.Segment.Dependent).IsTrue();
        await Assert.That(header.Segment.Address).IsEqualTo(SecondAddress);
        await Assert.That(() => Read(sequence, picture, dependent, Refresh)).Throws<InvalidDataException>();
        var independent = new H265TestSliceHeader(sequence, picture) { First = false, Address = SecondAddress, Refresh = true, SharedSet = -1 };
        await Assert.That(Read(sequence, picture, independent, Refresh).Segment.Dependent).IsFalse();
    }

    /// <summary>Checks that a slice that names a parameter set that was not sent, and a header that stops early, are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MissingSetsAndShortHeaders_ThrowInvalidData()
    {
        var sequence = new H265TestSequenceParameterSet();
        var picture = new H265TestPictureParameterSet();
        var written = new H265TestSliceHeader(sequence, picture) { Refresh = true, SharedSet = -1 };
        var empty = new H265ParameterSets();
        await Assert.That(() => H265SliceHeaderReader.Read(written.Build(), Refresh, empty, null, new())).Throws<InvalidDataException>();
        var extended = new H265TestPictureParameterSet { SliceHeaderExtension = true };
        var longHeader = new H265TestSliceHeader(sequence, extended) { Refresh = true, SharedSet = -1, ExtensionBytes = Entries };
        var sets = Sets(sequence, extended);
        var bytes = longHeader.Build();
        await Assert.That(() => H265SliceHeaderReader.Read(bytes.AsSpan(0, bytes.Length - 1).ToArray(), Refresh, sets, null, new())).Throws<InvalidDataException>();
    }

    /// <summary>Makes the short-term set that has one earlier picture.</summary>
    /// <returns>The set.</returns>
    private static H265TestReferencePictureSet OneBefore() => new() { EarlierStepsMinus1 = [0], EarlierUsed = [true] };

    /// <summary>Makes the short-term set that has two earlier pictures.</summary>
    /// <returns>The set.</returns>
    private static H265TestReferencePictureSet TwoBefore() => new() { EarlierStepsMinus1 = [0, 0], EarlierUsed = [true, true] };

    /// <summary>Makes the sets a stream has sent.</summary>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    /// <returns>The sets.</returns>
    private static H265ParameterSets Sets(H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture)
    {
        var sets = new H265ParameterSets();
        sets.Add(H265SequenceParameterSetReader.Read(sequence.Build()), []);
        sets.Add(H265PictureParameterSetReader.Read(picture.Build()), []);
        return sets;
    }

    /// <summary>Writes a header and reads it back.</summary>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    /// <param name="written">The header.</param>
    /// <param name="type">The NAL unit type.</param>
    /// <param name="previous">The header of the segment before it.</param>
    /// <returns>The header the reader gives.</returns>
    private static H265SliceHeader Read(H265TestSequenceParameterSet sequence, H265TestPictureParameterSet picture, H265TestSliceHeader written, int type, H265SliceHeader? previous = null)
    {
        var header = new H265SliceHeader();
        H265SliceHeaderReader.Read(written.Build(), type, Sets(sequence, picture), previous, header);
        return header;
    }
}
