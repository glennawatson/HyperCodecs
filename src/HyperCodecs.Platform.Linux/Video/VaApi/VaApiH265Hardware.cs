// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperCodecs;
using HyperCodecs.H265;

namespace HyperCodecs.Platform.Video.VaApi;

/// <summary>Reconstructs H.265 pictures on the graphics hardware through VA-API, from the headers, reference lists and picture buffer the C# decoder has already worked out.</summary>
[DebuggerDisplay("VaApiH265Hardware")]
internal sealed unsafe class VaApiH265Hardware : IH265Hardware, IDisposable
{
    /// <summary>The VA-API profile for the main profile: 8 bit 4:2:0.</summary>
    private const int MainProfile = 17;

    /// <summary>The VA-API buffer type of picture parameters.</summary>
    private const int PictureParameterBuffer = 0;

    /// <summary>The VA-API buffer type of slice parameters.</summary>
    private const int SliceParameterBuffer = 4;

    /// <summary>The VA-API buffer type of slice data.</summary>
    private const int SliceDataBuffer = 5;

    /// <summary>The surfaces kept beyond the pictures the stream may keep: the one being decoded and stand-ins for missing references.</summary>
    private const int ExtraSurfaces = 3;

    /// <summary>The flag of an entry that holds no picture.</summary>
    private const uint InvalidFlag = 0x1;

    /// <summary>The initial quantiser is stored relative to this.</summary>
    private const int InitialQuantiserBase = 26;

    /// <summary>The parallel merge level is stored relative to this.</summary>
    private const int MergeLevelBase = 2;

    /// <summary>The hardware decoding context.</summary>
    private readonly VaDecoderSession _session;

    /// <summary>The pictures that may be referred to, in the order of the decoded picture buffer field.</summary>
    private readonly List<H265Picture> _references = [];

    /// <summary>The slice parameter buffers, reused from picture to picture.</summary>
    private readonly List<VaBlock> _sliceBlocks = [];

    /// <summary>The picture parameter buffer.</summary>
    private readonly VaBlock _pictureBlock = new(VaH265Layout.PictureSize);

    /// <summary>The layout the tile boundaries were last taken from.</summary>
    private H265PictureLayout? _layout;

    /// <summary>The picture parameter set the layout was made from.</summary>
    private H265PictureParameterSet? _layoutPictureParameterSet;

    /// <summary>Initializes a new instance of the <see cref="VaApiH265Hardware"/> class.</summary>
    /// <param name="session">The hardware decoding context.</param>
    private VaApiH265Hardware(VaDecoderSession session) => _session = session;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint RentSurface() => _session.Rent();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ReturnSurface(uint surface) => _session.Return(surface);

    /// <inheritdoc/>
    public void Decode(H265HardwarePicture picture, VideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        CollectReferences(picture);
        WritePictureParameters(picture);
        while (_sliceBlocks.Count < picture.Slices.Count)
        {
            _sliceBlocks.Add(new(VaH265Layout.SliceSize));
        }

        for (var sliceIndex = 0; sliceIndex < picture.Slices.Count; sliceIndex++)
        {
            WriteSliceParameters(_sliceBlocks[sliceIndex], picture, sliceIndex);
        }

        Submit(picture);
        var shown = H265FrameConverter.ShownSize(picture.SequenceParameterSet);
        _session.Read(picture.Picture.Surface, frame, shown.X, shown.Y);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _session.Dispose();

    /// <summary>Opens a hardware context for a stream.</summary>
    /// <param name="sequenceParameterSet">The first sequence parameter set.</param>
    /// <param name="folder">The folder of the render node files.</param>
    /// <param name="failure">Receives why no context was made, when none was.</param>
    /// <returns>The hardware, or <see langword="null"/> when this system cannot decode the stream.</returns>
    internal static VaApiH265Hardware? TryOpen(H265SequenceParameterSet sequenceParameterSet, string folder, out DecoderFailure failure)
    {
        ArgumentNullException.ThrowIfNull(sequenceParameterSet);
        if (!VaH265Writer.IsSupported(sequenceParameterSet))
        {
            failure = new("The stream is not 8 bit 4:2:0 without scaling lists", 0);
            return null;
        }

        var surfaces = sequenceParameterSet.Ordering.MaximumDecodedPictureBuffering + ExtraSurfaces;
        var session = VaDecoderSession.TryOpen(folder, MainProfile, sequenceParameterSet.Width, sequenceParameterSet.Height, surfaces, out failure);
        return session is null ? null : new(session);
    }

    /// <summary>Writes the tile columns and rows, in coding tree blocks.</summary>
    /// <param name="block">The picture parameter buffer.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    internal void WriteTiles(VaBlock block, H265SequenceParameterSet sequenceParameterSet, H265PictureParameterSet pictureParameterSet)
    {
        if (!pictureParameterSet.Tiles.Enabled)
        {
            return;
        }

        if (_layout is null || !ReferenceEquals(_layoutPictureParameterSet, pictureParameterSet))
        {
            _layout = new(sequenceParameterSet, pictureParameterSet);
            _layoutPictureParameterSet = pictureParameterSet;
        }

        block.Set(VaH265Layout.TileColumnsMinus1, (byte)(pictureParameterSet.Tiles.Columns - 1));
        block.Set(VaH265Layout.TileRowsMinus1, (byte)(pictureParameterSet.Tiles.Rows - 1));
        VaH265Writer.WriteSizes(block, VaH265Layout.ColumnWidthMinus1, VaH265Layout.ColumnWidthCount, _layout.ColumnBoundaries);
        VaH265Writer.WriteSizes(block, VaH265Layout.RowHeightMinus1, VaH265Layout.RowHeightCount, _layout.RowBoundaries);
    }

    /// <summary>Picks the pictures the current one may refer to from the decoded picture buffer.</summary>
    /// <param name="picture">The picture being decoded.</param>
    /// <exception cref="InvalidDataException">The buffer holds more pictures than VA-API takes.</exception>
    private void CollectReferences(in H265HardwarePicture picture)
    {
        _references.Clear();
        foreach (var candidate in picture.Buffer)
        {
            if (candidate.ReferenceState != H265Picture.Unused)
            {
                _references.Add(candidate);
            }
        }

        if (_references.Count > VaH265Layout.ReferenceFrameCount)
        {
            throw new InvalidDataException("The stream keeps more reference pictures than the graphics driver takes.");
        }
    }

    /// <summary>Writes the picture parameters.</summary>
    /// <param name="picture">The picture being decoded.</param>
    private void WritePictureParameters(in H265HardwarePicture picture)
    {
        var block = _pictureBlock;
        block.Clear();
        block.SetHevcPicture(VaH265Layout.CurrentPicture, picture.Picture.Surface, picture.Picture.PictureOrderCount, 0);
        for (var referenceFrameIndex = 0; referenceFrameIndex < VaH265Layout.ReferenceFrameCount; referenceFrameIndex++)
        {
            var offset = VaH265Layout.ReferenceFrames + (referenceFrameIndex * VaH265Layout.EntrySize);
            if (referenceFrameIndex < _references.Count)
            {
                var reference = _references[referenceFrameIndex];
                block.SetHevcPicture(offset, reference.Surface, reference.PictureOrderCount, VaH265Writer.ReferenceFlags(reference, picture.References));
            }
            else
            {
                block.SetHevcPicture(offset, PictureEntry.NoSurface, 0, InvalidFlag);
            }
        }

        VaH265Writer.WriteSequenceParameters(block, picture.SequenceParameterSet);
        WritePictureLevelParameters(block, picture);
    }

    /// <summary>Writes the parameters that come from the picture parameter set and the first slice.</summary>
    /// <param name="block">The picture parameter buffer.</param>
    /// <param name="picture">The picture being decoded.</param>
    private void WritePictureLevelParameters(VaBlock block, in H265HardwarePicture picture)
    {
        var sequenceParameterSet = picture.SequenceParameterSet;
        var pictureParameterSet = picture.PictureParameterSet;
        block.Set(VaH265Layout.PictureFields, VaH265Writer.PictureFields(sequenceParameterSet, pictureParameterSet));
        block.Set(VaH265Layout.InitialQuantiserMinus26, (sbyte)(pictureParameterSet.Quantization.InitialQuantiser - InitialQuantiserBase));
        block.Set(VaH265Layout.DifferenceCodingUnitQuantiserDeltaDepth, (byte)pictureParameterSet.Quantization.DifferenceCodingUnitQuantiserDeltaDepth);
        block.Set(VaH265Layout.ChromaBlueQuantiserOffset, (sbyte)pictureParameterSet.Quantization.ChromaBlueQuantiserOffset);
        block.Set(VaH265Layout.ChromaRedQuantiserOffset, (sbyte)pictureParameterSet.Quantization.ChromaRedQuantiserOffset);
        block.Set(VaH265Layout.Logarithm2ParallelMergeLevelMinus2, (byte)(pictureParameterSet.Log2ParallelMergeLevel - MergeLevelBase));
        WriteTiles(block, sequenceParameterSet, pictureParameterSet);
        block.Set(VaH265Layout.SliceParsingFields, VaH265Writer.ParsingFields(picture));
        block.Set(VaH265Layout.NumberReferenceIndexList0DefaultMinus1, (byte)Math.Max(pictureParameterSet.NumberReferenceIndexL0Default - 1, 0));
        block.Set(VaH265Layout.NumberReferenceIndexList1DefaultMinus1, (byte)Math.Max(pictureParameterSet.NumberReferenceIndexL1Default - 1, 0));
        block.Set(VaH265Layout.PictureParameterSetBetaOffsetDividedBy2, (sbyte)pictureParameterSet.Deblocking.BetaOffsetDividedBy2);
        block.Set(VaH265Layout.PictureParameterSetClipThresholdOffsetDividedBy2, (sbyte)pictureParameterSet.Deblocking.ClippingThresholdOffsetDividedBy2);
        block.Set(VaH265Layout.NumberExtraSliceHeaderBits, (byte)pictureParameterSet.ExtraSliceHeaderBits);
        block.Set(VaH265Layout.ShortTermReferencePictureSetBits, (uint)picture.Slices[0].Header.ShortTerm.HeaderBits);
    }

    /// <summary>Writes the parameters of one slice segment.</summary>
    /// <param name="block">The slice parameter buffer.</param>
    /// <param name="picture">The picture being decoded.</param>
    /// <param name="index">The index of the slice segment.</param>
    private void WriteSliceParameters(VaBlock block, in H265HardwarePicture picture, int index)
    {
        var slice = picture.Slices[index];
        var header = slice.Header;
        var networkAbstractionLayer = picture.Bytes.Span.Slice(slice.Offset, slice.Length);
        var dataStart = H265NetworkAbstractionLayer.HeaderBytes + header.Segment.DataOffset;
        block.Clear();
        block.Set(VaH265Layout.SliceDataSize, (uint)slice.Length);
        block.Set(VaH265Layout.SliceDataByteOffset, (uint)dataStart);
        block.Set(VaH265Layout.SliceSegmentAddress, (uint)header.Segment.Address);
        WriteReferenceList(block, VaH265Layout.ReferencePictureList, slice.List0);
        WriteReferenceList(block, VaH265Layout.ReferencePictureList + VaH265Layout.ReferenceListCount, slice.List1);
        block.Set(VaH265Layout.LongSliceFlags, VaH265Writer.SliceFlags(header, index == picture.Slices.Count - 1));
        VaH265Writer.WriteSliceSettings(block, header, picture.PictureParameterSet);
        if (header.Weights is { } weights)
        {
            VaH265Writer.WriteWeights(block, weights);
        }

        block.Set(VaH265Layout.NumberEntryPointOffsets, (ushort)header.Segment.EntryPoints.Length);
        block.Set(VaH265Layout.SliceDataNumberEmulationPreventionBytes, (ushort)VaH265Writer.CountPreventionBytes(networkAbstractionLayer, dataStart));
    }

    /// <summary>Writes a reference picture list as indexes into the decoded picture buffer field.</summary>
    /// <param name="block">The slice parameter buffer.</param>
    /// <param name="offset">Where the list is.</param>
    /// <param name="list">The pictures of the list.</param>
    private void WriteReferenceList(VaBlock block, int offset, List<H265Picture> list)
    {
        for (var referenceListIndex = 0; referenceListIndex < VaH265Layout.ReferenceListCount; referenceListIndex++)
        {
            var index = referenceListIndex < list.Count ? _references.IndexOf(list[referenceListIndex]) : -1;
            block.Set(offset + referenceListIndex, index >= 0 ? (byte)index : VaH265Writer.NoReference);
        }
    }

    /// <summary>Hands the hardware the buffers of the picture and runs it.</summary>
    /// <param name="picture">The picture being decoded.</param>
    private void Submit(in H265HardwarePicture picture)
    {
        _session.Begin(picture.Picture.Surface);
        try
        {
            _session.Add(PictureParameterBuffer, _pictureBlock);
            fixed (byte* bytes = picture.Bytes.Span)
            {
                for (var sliceIndex = 0; sliceIndex < picture.Slices.Count; sliceIndex++)
                {
                    _session.Add(SliceParameterBuffer, _sliceBlocks[sliceIndex]);
                    var slice = picture.Slices[sliceIndex];
                    _session.Add(SliceDataBuffer, bytes + slice.Offset, (uint)slice.Length);
                }
            }
        }
        finally
        {
            _session.End();
        }
    }
}
