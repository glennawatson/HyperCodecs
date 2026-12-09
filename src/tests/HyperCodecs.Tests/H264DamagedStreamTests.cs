// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks that every single-byte change and every truncation of an H.264 picture gives whole frames or a format error in both decoding engines.</summary>
public sealed class H264DamagedStreamTests
{
    /// <summary>The seed of the first macroblock of the intra picture.</summary>
    private const int FirstSeed = 3;

    /// <summary>The picture order count of the predicted picture.</summary>
    private const int PredictedOrder = 4;

    /// <summary>The frame number of the bidirectional picture.</summary>
    private const int BidirectionalFrame = 2;

    /// <summary>The frame number of the bidirectional picture.</summary>
    private const int BidirectionalFrameNumber = 2;

    /// <summary>The picture order count of the bidirectional picture.</summary>
    private const int BidirectionalOrder = 2;

    /// <summary>The byte values written over each position in turn.</summary>
    private static readonly byte[] Overwrites = [0x00, 0x01, 0x7F, 0x80, 0xFF, 0x55];

    /// <summary>Checks every byte of every NAL unit of the pictures, one change at a time.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <param name="bidirectional">Whether the clip ends with a bidirectional picture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Decode_AnyByteChanged_GivesWholeFramesOrAFormatError(bool interlaced, bool bidirectional)
    {
        var sequenceParameterSet = H264FullDecoderTests.SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        await Assert.That(CountByteFailures(sequenceParameterSet, pictureParameterSet, Clip(sequenceParameterSet, pictureParameterSet, bidirectional))).IsEqualTo(0);
    }

    /// <summary>Checks every byte of every NAL unit of pictures coded as pairs of fields, one change at a time.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_AnyByteChangedInFieldPictures_GivesWholeFramesOrAFormatError()
    {
        var sequenceParameterSet = H264FullDecoderTests.InterlacedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        await Assert.That(CountByteFailures(sequenceParameterSet, pictureParameterSet, FieldClip(sequenceParameterSet, pictureParameterSet))).IsEqualTo(0);
    }

    /// <summary>Checks every length of every NAL unit of the pictures.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_AnyUnitTruncated_GivesWholeFramesOrAFormatError(bool interlaced)
    {
        var sequenceParameterSet = H264FullDecoderTests.SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var clip = Clip(sequenceParameterSet, pictureParameterSet, true);
        using var decoder = new ReplacedUnitDecoder(sequenceParameterSet, pictureParameterSet, clip);
        var failures = 0;
        for (var picture = 0; picture < clip.Count; picture++)
        {
            for (var unit = 0; unit < clip[picture].Length; unit++)
            {
                for (var length = 0; length < clip[picture][unit].Length; length++)
                {
                    failures += decoder.Decode(picture, unit, clip[picture][unit].AsSpan(0, length)) ? 0 : 1;
                }
            }
        }

        await Assert.That(failures).IsEqualTo(0);
    }

    /// <summary>Changes every byte of every NAL unit of a clip to each of a few values and decodes the clip each time.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="clip">The NAL units of each picture.</param>
    /// <returns>The number of changes that gave a frame that is not whole or an error that is not a format error.</returns>
    private static int CountByteFailures(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, List<byte[][]> clip)
    {
        using var decoder = new ReplacedUnitDecoder(sequenceParameterSet, pictureParameterSet, clip);
        var failures = 0;
        for (var picture = 0; picture < clip.Count; picture++)
        {
            for (var unit = 0; unit < clip[picture].Length; unit++)
            {
                var original = clip[picture][unit];
                var damaged = original.ToArray();
                for (var position = 0; position < damaged.Length; position++)
                {
                    foreach (var overwrite in Overwrites)
                    {
                        damaged[position] = overwrite;
                        failures += decoder.Decode(picture, unit, damaged) ? 0 : 1;
                    }

                    damaged[position] = original[position];
                }
            }
        }

        return failures;
    }

    /// <summary>Makes an I pair of fields, a P pair of fields and a B field.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>The NAL units of each picture; each field is one picture.</returns>
    private static List<byte[][]> FieldClip(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet)
    {
        var count = sequenceParameterSet.WidthMacroblocks * sequenceParameterSet.HeightMapUnits;
        var seeds = H264FullDecoderTests.Seeds(FirstSeed, count);
        var skipped = H264FullDecoderTests.SkippedSeeds(count);
        return
        [
            new H264TestSlice { IsInstantaneousDecodingRefresh = true, FieldPicture = true, Macroblocks = seeds }.Build(sequenceParameterSet, pictureParameterSet),
            new H264TestSlice { FieldPicture = true, BottomField = true, OrderLeastSignificantBits = 1, Macroblocks = seeds }.Build(sequenceParameterSet, pictureParameterSet),
            new H264TestSlice
        { Type = H264TestSlice.PredictedType, FrameNumber = 1, FieldPicture = true, OrderLeastSignificantBits = PredictedOrder, Macroblocks = skipped }
            .Build(sequenceParameterSet, pictureParameterSet),
            new H264TestSlice
        { Type = H264TestSlice.PredictedType, FrameNumber = 1, FieldPicture = true, BottomField = true, OrderLeastSignificantBits = PredictedOrder + 1, Macroblocks = skipped }
            .Build(sequenceParameterSet, pictureParameterSet),
            new H264TestSlice
        {
            Type = H264TestSlice.BidirectionalType,
            FrameNumber = BidirectionalFrameNumber,
            FieldPicture = true,
            OrderLeastSignificantBits = BidirectionalOrder,
            ReferenceIndicator = 0,
            Macroblocks = skipped,
        }.Build(sequenceParameterSet, pictureParameterSet),
        ];
    }

    /// <summary>Makes an intra picture, a predicted picture and optionally a bidirectional picture between them.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="bidirectional">Whether to add the bidirectional picture.</param>
    /// <returns>The NAL units of each picture.</returns>
    private static List<byte[][]> Clip(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, bool bidirectional)
    {
        var count = sequenceParameterSet.FrameMacroblocks;
        List<byte[][]> clip =
        [
            new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = H264FullDecoderTests.Seeds(FirstSeed, count) }.Build(sequenceParameterSet, pictureParameterSet),
            new H264TestSlice
        { Type = H264TestSlice.PredictedType, FrameNumber = 1, OrderLeastSignificantBits = PredictedOrder, Macroblocks = H264FullDecoderTests.Seeds(FirstSeed, count) }
            .Build(sequenceParameterSet, pictureParameterSet),
        ];
        if (bidirectional)
        {
            var between = new H264TestSlice
            {
                Type = H264TestSlice.BidirectionalType,
                FrameNumber = BidirectionalFrame,
                OrderLeastSignificantBits = BidirectionalOrder,
                ReferenceIndicator = 0,
                Macroblocks = H264FullDecoderTests.SkippedSeeds(count),
            };
            clip.Add(between.Build(sequenceParameterSet, pictureParameterSet));
        }

        return clip;
    }

    /// <summary>
    /// Decodes a clip in which one NAL unit is replaced, with one decoder that is reset before each clip.
    /// The packets of the pictures that are not changed are made once and reused.
    /// </summary>
    private sealed class ReplacedUnitDecoder : IDisposable
    {
        /// <summary>The NAL units of each picture.</summary>
        private readonly List<byte[][]> _clip;

        /// <summary>The packet of each picture as it was made.</summary>
        private readonly MediaPacket[] _packets;

        /// <summary>The packet of the picture with the replaced unit.</summary>
        private readonly MediaPacket _replaced = new();

        /// <summary>The length-prefixed NAL units of the picture with the replaced unit.</summary>
        private readonly ArrayBufferWriter<byte> _replacedData = new();

        /// <summary>The pictures the decoder gave, handed back after each packet.</summary>
        private readonly List<VideoFrame> _frames = [];

        /// <summary>The decoder.</summary>
        private readonly H264Decoder _decoder;

        /// <summary>Initializes a new instance of the <see cref="ReplacedUnitDecoder"/> class.</summary>
        /// <param name="sequenceParameterSet">The sequence parameter set.</param>
        /// <param name="pictureParameterSet">The picture parameter set.</param>
        /// <param name="clip">The NAL units of each picture.</param>
        internal ReplacedUnitDecoder(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, List<byte[][]> clip)
        {
            _clip = clip;
            _packets = H264TestDecoder.MakePackets(clip);
            _decoder = H264TestDecoder.Create(sequenceParameterSet, pictureParameterSet);
        }

        /// <inheritdoc/>
        public void Dispose() => _decoder.Dispose();

        /// <summary>Decodes the clip with one NAL unit replaced, from a reset decoder.</summary>
        /// <param name="picture">The index of the picture that holds the unit.</param>
        /// <param name="unit">The index of the unit in the picture.</param>
        /// <param name="replacement">What the unit becomes.</param>
        /// <returns>Whether every packet gave whole frames or a format error and nothing else.</returns>
        internal bool Decode(int picture, int unit, ReadOnlySpan<byte> replacement)
        {
            _decoder.Reset();
            for (var index = 0; index < _packets.Length; index++)
            {
                var packet = index == picture ? Replace(picture, unit, replacement) : _packets[index];
                try
                {
                    _decoder.Decode(packet, _frames);
                }
                catch (InvalidDataException)
                {
                    // A rejected picture is the expected outcome of damage; the next picture must still decode or be rejected.
                }

                H264TestDecoder.Recycle(_decoder, _frames);
            }

            _decoder.Flush(_frames);
            H264TestDecoder.Recycle(_decoder, _frames);
            return true;
        }

        /// <summary>Fills the replaced picture's packet with its NAL units, one of them replaced.</summary>
        /// <param name="picture">The index of the picture.</param>
        /// <param name="unit">The index of the unit to replace.</param>
        /// <param name="replacement">What the unit becomes.</param>
        /// <returns>The packet.</returns>
        private MediaPacket Replace(int picture, int unit, ReadOnlySpan<byte> replacement)
        {
            var units = _clip[picture];
            _replacedData.ResetWrittenCount();
            for (var index = 0; index < units.Length; index++)
            {
                var data = index == unit ? replacement : units[index];
                BinaryPrimitives.WriteInt32BigEndian(_replacedData.GetSpan(sizeof(int)), data.Length);
                _replacedData.Advance(sizeof(int));
                _replacedData.Write(data);
            }

            _replacedData.WrittenSpan.CopyTo(_replaced.Begin(0, _replacedData.WrittenCount, picture, 0, isKey: true));
            return _replaced;
        }
    }
}
