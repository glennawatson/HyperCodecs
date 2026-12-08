// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks how decoded pictures are matched to a stream, how the decoded picture buffer gives frames, and the small helpers of the H.265 decoder.</summary>
public sealed class H265PictureStateTests
{
    /// <summary>The side of the default sequence parameter set.</summary>
    private const int DefaultSide = 64;

    /// <summary>The side that differs from the default one.</summary>
    private const int OtherSide = 80;

    /// <summary>The base 2 logarithm of the default coding tree block.</summary>
    private const int DefaultTreeLog2 = 4;

    /// <summary>The base 2 logarithm of the larger coding tree block.</summary>
    private const int LargerTreeLog2 = 5;

    /// <summary>The chroma format index of 4:2:0.</summary>
    private const int Yuv420 = 1;

    /// <summary>The chroma format index of 4:2:2.</summary>
    private const int Yuv422 = 2;

    /// <summary>The chroma format index of 4:4:4.</summary>
    private const int Yuv444 = 3;

    /// <summary>The side of the test frames.</summary>
    private const int FrameSide = 16;

    /// <summary>The highest NAL unit type.</summary>
    private const int LastType = 63;

    /// <summary>The last NAL unit type of the trailing and leading slices.</summary>
    private const int LastEarlySlice = 9;

    /// <summary>The first random access point type, a broken link access picture.</summary>
    private const int FirstRandomAccess = 16;

    /// <summary>The last broken link access type.</summary>
    private const int LastBrokenLink = 18;

    /// <summary>The first instantaneous decoding refresh type.</summary>
    private const int FirstRefresh = 19;

    /// <summary>The last instantaneous decoding refresh type.</summary>
    private const int LastRefresh = 20;

    /// <summary>The clean random access type, the last slice type of the intra random access points.</summary>
    private const int CleanRandomAccess = 21;

    /// <summary>The last reserved random access type.</summary>
    private const int LastRandomAccess = 23;

    /// <summary>The first leading picture type that is skipped.</summary>
    private const int FirstSkippedLeading = 8;

    /// <summary>The last leading picture type that is skipped.</summary>
    private const int LastSkippedLeading = 9;

    /// <summary>The last type that may be a sub-layer non-reference picture.</summary>
    private const int LastNonReference = 14;

    /// <summary>The number of entries in the test scan.</summary>
    private const int ScanEntries = 3;

    /// <summary>The index of the last entry in the test scan.</summary>
    private const int LastEntry = 2;

    /// <summary>A picture order count whose low bits the reference search compares.</summary>
    private const int LowOrder = 5;

    /// <summary>The mask of the low bits the reference search compares.</summary>
    private const int LowMask = 15;

    /// <summary>The picture order count of the picture that comes late.</summary>
    private const int LatePictureOrder = 2;

    /// <summary>Checks which sets a picture made for one set can be reused for.</summary>
    /// <param name="change">The change to the set: none, width, height, mono, 422 or tree.</param>
    /// <param name="fits">Whether the picture fits.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("none", true)]
    [Arguments("width", false)]
    [Arguments("height", false)]
    [Arguments("mono", false)]
    [Arguments("422", false)]
    [Arguments("tree", false)]
    public async Task Fits_ComparesSizeFormatAndLayout(string change, bool fits)
    {
        var (sequence, layout) = Layout(new());
        var picture = new H265Picture(sequence, layout);
        var other = new H265TestSequenceParameterSet
        {
            Width = change == "width" ? OtherSide : DefaultSide,
            Height = change == "height" ? OtherSide : DefaultSide,
            ChromaFormat = change switch
            {
                "mono" => 0,
                "422" => Yuv422,
                _ => Yuv420,
            },
            CodingTreeLog2 = change == "tree" ? LargerTreeLog2 : DefaultTreeLog2,
            MaximumTransformLog2 = change == "tree" ? LargerTreeLog2 : DefaultTreeLog2,
        };
        var (otherSequence, otherLayout) = Layout(other);
        await Assert.That(picture.Fits(otherSequence, otherLayout)).IsEqualTo(fits);
    }

    /// <summary>Checks that a monochrome picture fits a monochrome set.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Fits_MonochromeWithMonochrome_IsTrue()
    {
        var (sequence, layout) = Layout(new() { ChromaFormat = 0 });
        await Assert.That(new H265Picture(sequence, layout).Fits(sequence, layout)).IsTrue();
    }

    /// <summary>Checks that the buffer gives the frames of waiting pictures, and nothing when none waits or the waiting one has no frame.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TakeNextFrame_GivesTheFrameOfTheFirstWaitingPicture()
    {
        var (sequence, _) = Layout(new());
        var buffer = new H265DecodedPictureBuffer();
        await Assert.That(buffer.TakeNextFrame() is null).IsTrue();
        var frame = new VideoFrame(FrameSide, FrameSide, 0);
        var late = new H265Picture(sequence) { NeededForOutput = true, PictureOrderCount = LatePictureOrder, OutputFrame = new(FrameSide, FrameSide, 0) };
        var early = new H265Picture(sequence) { NeededForOutput = true, PictureOrderCount = 1, OutputFrame = frame };
        buffer.Pictures.Add(late);
        buffer.Pictures.Add(early);
        await Assert.That(buffer.TakeNextFrame()).IsSameReferenceAs(frame);
        await Assert.That(early.OutputFrame is null).IsTrue();
        late.OutputFrame = null;
        await Assert.That(buffer.TakeNextFrame() is null).IsTrue();
    }

    /// <summary>Checks which NAL unit types are slices, random access points and the other kinds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NetworkAbstractionLayer_TypePredicates_FollowTheSpecification()
    {
        for (var type = 0; type <= LastType; type++)
        {
            var slice = type is <= LastEarlySlice or (>= FirstRandomAccess and <= CleanRandomAccess);
            await Assert.That(H265NetworkAbstractionLayer.IsSlice(type)).IsEqualTo(slice);
            await Assert.That(H265NetworkAbstractionLayer.IsIntraRandomAccessPoint(type)).IsEqualTo(type is >= FirstRandomAccess and <= LastRandomAccess);
            await Assert.That(H265NetworkAbstractionLayer.IsInstantaneousDecodingRefresh(type)).IsEqualTo(type is FirstRefresh or LastRefresh);
            await Assert.That(H265NetworkAbstractionLayer.IsBrokenLinkAccess(type)).IsEqualTo(type is >= FirstRandomAccess and <= LastBrokenLink);
            await Assert.That(H265NetworkAbstractionLayer.IsRandomAccessSkippedLeading(type)).IsEqualTo(type is FirstSkippedLeading or LastSkippedLeading);
            await Assert.That(H265NetworkAbstractionLayer.IsSubLayerNonReference(type)).IsEqualTo(type <= LastNonReference && (type & 1) == 0);
        }
    }

    /// <summary>Checks that a position is found in a scan, and that one that is not in it gives the first.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IndexOf_FindsPositionsInAScan()
    {
        H265ScanPosition[] scan = [new(0, 0), new(1, 0), new(0, 1)];
        await Assert.That(scan.Length).IsEqualTo(ScanEntries);
        await Assert.That(H265ResidualReader.IndexOf(scan, 0, 1)).IsEqualTo(LastEntry);
        await Assert.That(H265ResidualReader.IndexOf(scan, 1, 1)).IsEqualTo(0);
    }

    /// <summary>Checks that a filter that would read past its samples is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CheckReadable_PastTheEnd_Throws()
    {
        H265InterpolationEightBit.CheckReadable(LatePictureOrder, 1);
        await Assert.That(static () => H265InterpolationEightBit.CheckReadable(LatePictureOrder, LatePictureOrder)).Throws<InvalidOperationException>();
    }

    /// <summary>Checks the optional parts of a slice header and its weights.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Header_OptionalParts_AreNullUntilSet()
    {
        var header = new H265SliceHeader();
        await Assert.That(header.Weights is null).IsTrue();
        header.HasWeights = true;
        await Assert.That(header.Weights is null).IsFalse();
        await Assert.That(header.WeightStorage.List1 is null).IsTrue();
        header.WeightStorage.HasList1 = true;
        await Assert.That(header.WeightStorage.List1 is null).IsFalse();
    }

    /// <summary>Checks that a row can be deblocked only when it and the row below it are decoded.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CanDeblock_NeedsTheRowAndTheRowBelow()
    {
        var (sequence, layout) = Layout(new());
        var picture = new H265Picture(sequence, layout);
        var last = picture.RowsDecoded.Length - 1;
        picture.RowsDecoded[0] = layout.WidthInCodingTreeBlocks;
        await Assert.That(picture.CanDeblock(0)).IsFalse();
        picture.RowsDecoded[1] = layout.WidthInCodingTreeBlocks;
        await Assert.That(picture.CanDeblock(0)).IsTrue();
        await Assert.That(picture.CanDeblock(last)).IsFalse();
        picture.RowsDecoded[last] = layout.WidthInCodingTreeBlocks;
        await Assert.That(picture.CanDeblock(last)).IsTrue();
        picture.WaitForDecodedRow(0, null);
        picture.WaitForDecodedRow(0, null);
        await Assert.That(new H265Picture(sequence).RowsDecoded.Length).IsEqualTo(0);
        new H265Picture(sequence).WaitForDecodedRow(0, null);
    }

    /// <summary>Checks how a picture is found among the reference pictures by its order count or the low bits of it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindReference_SkipsPicturesNotUsedForReference()
    {
        var (sequence, _) = Layout(new());
        var buffer = new H265DecodedPictureBuffer();
        var unused = new H265Picture(sequence) { PictureOrderCount = LowOrder, ReferenceState = 0 };
        var used = new H265Picture(sequence) { PictureOrderCount = LowOrder + LowMask + 1, ReferenceState = 1 };
        buffer.Pictures.Add(unused);
        buffer.Pictures.Add(used);
        await Assert.That(H265ReferencePictureSetDerivation.FindReference(buffer, LowOrder, LowMask)).IsSameReferenceAs(used);
        await Assert.That(H265ReferencePictureSetDerivation.FindReference(buffer, LowOrder, -1) is null).IsTrue();
        await Assert.That(H265ReferencePictureSetDerivation.FindReference(buffer, LowOrder + LowMask + 1, -1)).IsSameReferenceAs(used);
    }

    /// <summary>Checks that separate colour planes make the chroma array type 0.</summary>
    /// <param name="separate">Whether the planes are separate.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ChromaArrayType_FollowsSeparatePlanes(bool separate)
    {
        var set = H265SequenceParameterSetReader.Read(new H265TestSequenceParameterSet { ChromaFormat = Yuv444, SeparatePlanes = separate }.Build());
        await Assert.That(set.ChromaArrayType).IsEqualTo(separate ? 0 : Yuv444);
    }

    /// <summary>Makes a sequence parameter set and the layout of pictures that use it.</summary>
    /// <param name="written">The set to write.</param>
    /// <returns>The set and the layout.</returns>
    private static (H265SequenceParameterSet Sequence, H265PictureLayout Layout) Layout(H265TestSequenceParameterSet written)
    {
        var sequence = H265SequenceParameterSetReader.Read(written.Build());
        var picture = H265PictureParameterSetReader.Read(new H265TestPictureParameterSet().Build());
        return (sequence, new(sequence, picture));
    }
}
