// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;
using HyperCodecs.Platform.Video;
using HyperCodecs.Platform.Video.VaApi;

namespace HyperCodecs.Tests;

/// <summary>Checks the hardware H.265 reconstruction: which streams open, and how pictures and tiles are described to the driver.</summary>
public sealed class VaApiH265HardwareTests
{
    /// <summary>A file with small coding tree blocks, so a picture has several tile columns and rows.</summary>
    private const string TiledFile = "h265-ctu16.mp4";

    /// <summary>The chroma format of 4:2:2 video.</summary>
    private const int Chroma422 = 2;

    /// <summary>The reference pictures VA-API takes, and one more.</summary>
    private const int TooManyReferences = VaH265Layout.ReferenceFrameCount + 1;

    /// <summary>The tile columns and rows of the test pictures.</summary>
    private const int Tiles = 2;

    /// <summary>The identifier of the copy of a picture parameter set.</summary>
    private const int CopyIdentifier = 99;

    /// <summary>A stream the hardware path does not take gives the reason and no hardware.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryOpen_UnsupportedStream_GivesTheReason()
    {
        using var folder = new VaTestFolder();
        var sps = Sequence(TiledFile) with { ChromaFormat = Chroma422 };

        var hardware = VaApiH265Hardware.TryOpen(sps, folder.Path, out var failure);

        await Assert.That(hardware).IsNull();
        await Assert.That(failure.Step).IsEqualTo("The stream is not 8 bit 4:2:0 without scaling lists");
    }

    /// <summary>A folder without render nodes gives the no render node failure.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryOpen_FolderWithoutRenderNodes_GivesNoRenderNodeFailure()
    {
        using var folder = new VaTestFolder();

        var hardware = VaApiH265Hardware.TryOpen(Sequence(TiledFile), folder.Path, out var failure);

        await Assert.That(hardware).IsNull();
        await Assert.That(failure.Step).IsEqualTo("There is no DRM render node");
    }

    /// <summary>A picture whose decoded picture buffer holds more references than VA-API takes throws InvalidDataException.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Decode_MoreReferencesThanTheDriverTakes_ThrowsInvalidDataException()
    {
        var recorded = RecordFirstPicture(out var hardware);
        using var disposable = hardware;
        var sps = recorded.SequenceParameterSet;
        var buffer = new List<H265Picture>();
        for (var index = 0; index < TooManyReferences; index++)
        {
            buffer.Add(new(sps) { ReferenceState = H265Picture.ShortTerm });
        }

        var frame = new VideoFrame(sps.Width, sps.Height, 0);

        await Assert.That(() => hardware.Decode(recorded with { Buffer = buffer }, frame)).Throws<InvalidDataException>();
    }

    /// <summary>The tile columns and rows are written from the layout, which is made again only for a different picture parameter set.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task WriteTiles_TilesEnabled_WritesColumnsAndRows()
    {
        var sps = Sequence(TiledFile);
        const int TransformSkipLog2 = 2;
        H265PictureParameterSetRange range = new(TransformSkipLog2, false, false, 0, [], [], 0, 0);
        var tiled = new H265PictureParameterSet(0, 0, default, 0, 1, 1, default, new(true, Tiles, Tiles, true, [], [], true), default, null, 1, range);
        var copy = tiled with { Identifier = CopyIdentifier };
        VaBlock first = new(VaH265Layout.PictureSize);
        VaBlock again = new(VaH265Layout.PictureSize);
        VaBlock other = new(VaH265Layout.PictureSize);
        VaBlock untiled = new(VaH265Layout.PictureSize);
        H265PictureLayout layout = new(sps, tiled);
        VaH265TileLayoutCache cache = default;

        VaH265Writer.WriteTiles(first, sps, tiled, ref cache);
        var firstLayout = cache.Layout;
        VaH265Writer.WriteTiles(again, sps, tiled, ref cache);
        var repeatedLayout = cache.Layout;
        VaH265Writer.WriteTiles(other, sps, copy, ref cache);
        VaH265Writer.WriteTiles(untiled, sps, tiled with { Tiles = tiled.Tiles with { Enabled = false } }, ref cache);

        await Assert.That(ReferenceEquals(firstLayout, repeatedLayout)).IsTrue();
        await Assert.That(ReferenceEquals(firstLayout, cache.Layout)).IsFalse();
        await Assert.That(first.Bytes[VaH265Layout.TileColumnsMinus1]).IsEqualTo((byte)(Tiles - 1));
        await Assert.That(first.Bytes[VaH265Layout.TileRowsMinus1]).IsEqualTo((byte)(Tiles - 1));
        await Assert.That(BitConverter.ToUInt16(first.Bytes, VaH265Layout.ColumnWidthMinus1)).IsEqualTo((ushort)(layout.ColumnBoundaries[1] - layout.ColumnBoundaries[0] - 1));
        await Assert.That(BitConverter.ToUInt16(first.Bytes, VaH265Layout.RowHeightMinus1)).IsEqualTo((ushort)(layout.RowBoundaries[1] - layout.RowBoundaries[0] - 1));
        await Assert.That(again.Bytes).IsEquivalentTo(first.Bytes);
        await Assert.That(other.Bytes).IsEquivalentTo(first.Bytes);
        await Assert.That(untiled.Bytes[VaH265Layout.TileColumnsMinus1]).IsEqualTo((byte)0);
    }

    /// <summary>Reads the first sequence parameter set of an H.265 fixture.</summary>
    /// <param name="file">The fixture.</param>
    /// <returns>The set.</returns>
    private static H265SequenceParameterSet Sequence(string file) => Required.Value(H265Decoder.ReadFirstSequenceParameterSet(VaTestStreams.VideoTrack(file)));

    /// <summary>Decodes the first picture of the tiled fixture on the hardware and keeps what the C# decoder handed over.</summary>
    /// <param name="hardware">Receives the open hardware, which the caller disposes.</param>
    /// <returns>The picture.</returns>
    private static H265HardwarePicture RecordFirstPicture(out VaApiH265Hardware hardware)
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip.Test("VA-API is only used on Linux.");
        }

        var track = VaTestStreams.VideoTrack(TiledFile);
        var opened = VaApiH265Hardware.TryOpen(Sequence(TiledFile), VaDisplay.DeviceFolder, out var failure);
        if (opened is null)
        {
            Skip.Test($"This machine has no hardware H.265 decoder: {failure}");
        }

        hardware = Required.Value(opened);
        var recorder = new VaH265HardwareRecorder(hardware);
        using var decoder = H265Decoder.CreateForHardware(track, recorder);
        _ = VaTestStreams.DecodeAll(TiledFile, decoder);
        return Required.Value(recorder.Last);
    }
}
