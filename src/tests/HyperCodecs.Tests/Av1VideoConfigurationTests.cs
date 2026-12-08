// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Av1;

namespace HyperCodecs.Tests;

/// <summary>Checks which AV1 tracks the managed decoder opens and that a damaged codec configuration record is refused.</summary>
public sealed class Av1VideoConfigurationTests
{
    /// <summary>The side of the tracks and sequences used by most cases.</summary>
    private const int Side = 16;

    /// <summary>The largest side the decoder accepts.</summary>
    private const int LargestSide = 128;

    /// <summary>The record header for an eight-bit monochrome Main profile stream.</summary>
    private const string RecordHeader = "81001000";

    /// <summary>The metadata and padding OBUs, each with an empty payload.</summary>
    private const string SkippedUnits = "2A007A00";

    /// <summary>An OBU of a kind that has no place in a configuration record: a temporal delimiter.</summary>
    private const string TemporalDelimiter = "1200";

    /// <summary>The OBU header byte of a sequence header with a size field.</summary>
    private const string SequenceHeaderByte = "0A";

    /// <summary>Checks that tracks that are not AV1 video, or that are too large or empty, are not opened.</summary>
    /// <param name="kind">The track kind.</param>
    /// <param name="codec">The track codec.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MediaTrackKind.Audio, MediaCodec.Av1, Side, Side)]
    [Arguments(MediaTrackKind.Video, MediaCodec.H264, Side, Side)]
    [Arguments(MediaTrackKind.Video, MediaCodec.Av1, 0, Side)]
    [Arguments(MediaTrackKind.Video, MediaCodec.Av1, Side, 0)]
    [Arguments(MediaTrackKind.Video, MediaCodec.Av1, LargestSide + 1, Side)]
    [Arguments(MediaTrackKind.Video, MediaCodec.Av1, Side, LargestSide + 1)]
    public async Task TryRead_UnsupportedTrack_ReturnsFalse(MediaTrackKind kind, MediaCodec codec, int width, int height)
    {
        MediaTrack track = new(0, kind, codec, 0, 0, 0, width, height, default);
        await Assert.That(Av1VideoConfiguration.TryRead(track, out var sequence)).IsFalse();
        await Assert.That(sequence.HasValue).IsFalse();
        await Assert.That(Av1Decoder.ReorderDepth(track)).IsEqualTo(-1);
    }

    /// <summary>Checks that a track with no configuration record is opened without a sequence.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_NoConfiguration_OpensWithoutSequence()
    {
        await Assert.That(Av1VideoConfiguration.TryRead(Track(string.Empty), out var sequence)).IsTrue();
        await Assert.That(sequence.HasValue).IsFalse();
        await Assert.That(Av1Decoder.ReorderDepth(Track(string.Empty))).IsEqualTo(0);
    }

    /// <summary>Checks a record with only the fixed fields and a record with a sequence between skipped units.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_ValidRecords_ReturnTheSequence()
    {
        await Assert.That(Av1VideoConfiguration.TryRead(Track(RecordHeader), out var empty)).IsTrue();
        await Assert.That(empty.HasValue).IsFalse();
        await Assert.That(Av1VideoConfiguration.TryRead(Track("81001010"), out var delayed)).IsTrue();
        await Assert.That(delayed.HasValue).IsFalse();
        await Assert.That(Av1VideoConfiguration.TryRead(Track(RecordHeader + SkippedUnits + SequenceUnit(new()) + SkippedUnits), out var sequence)).IsTrue();
        await Assert.That(sequence.GetValueOrDefault().Size.Width).IsEqualTo(Side);
    }

    /// <summary>Checks that a damaged record is refused with a format error, and that the decoder reports such a track as unavailable.</summary>
    /// <param name="recordHex">The damaged record in hex.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("810010")]
    [Arguments("80001000")]
    [Arguments("81001020")]
    [Arguments("81001001")]
    [Arguments(RecordHeader + TemporalDelimiter)]
    public async Task TryRead_DamagedRecord_ThrowsInvalidData(string recordHex)
    {
        var track = Track(recordHex);
        await Assert.That(() => Av1VideoConfiguration.TryRead(track, out _)).Throws<InvalidDataException>();
        await Assert.That(Av1Decoder.ReorderDepth(track)).IsEqualTo(-1);
    }

    /// <summary>Checks that a second sequence header in the record is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_TwoSequenceHeaders_ThrowsInvalidData()
    {
        var unit = SequenceUnit(new());
        var track = Track(RecordHeader + unit + unit);
        await Assert.That(() => Av1VideoConfiguration.TryRead(track, out _)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that records that need another profile, layout, or a larger picture than the track allows are not opened.</summary>
    /// <param name="recordHex">The record in hex.</param>
    /// <param name="width">The track width.</param>
    /// <param name="height">The track height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("81201000", Side, Side)]
    [Arguments("81000000", Side, Side)]
    public async Task TryRead_UnsupportedRecordLayout_ReturnsFalse(string recordHex, int width, int height)
    {
        MediaTrack track = new(0, MediaTrackKind.Video, MediaCodec.Av1, 0, 0, 0, width, height, Convert.FromHexString(recordHex));
        await Assert.That(Av1VideoConfiguration.TryRead(track, out _)).IsFalse();
    }

    /// <summary>Checks that a sequence smaller than the track, or with superblocks too small for the track, is not opened.</summary>
    /// <param name="sequenceWidth">The sequence width.</param>
    /// <param name="sequenceHeight">The sequence height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Side, LargestSide)]
    [Arguments(LargestSide, Side)]
    [Arguments(LargestSide, LargestSide)]
    public async Task TryRead_SequenceDoesNotFitTrack_ReturnsFalse(int sequenceWidth, int sequenceHeight)
    {
        var sequence = SequenceUnit(new() { Width = sequenceWidth, Height = sequenceHeight });
        MediaTrack track = new(0, MediaTrackKind.Video, MediaCodec.Av1, 0, 0, 0, LargestSide, LargestSide, Convert.FromHexString(RecordHeader + sequence));
        await Assert.That(Av1VideoConfiguration.TryRead(track, out _)).IsFalse();
    }

    /// <summary>Builds a track with a configuration record.</summary>
    /// <param name="recordHex">The record in hex.</param>
    /// <returns>The track.</returns>
    private static MediaTrack Track(string recordHex) => new(0, MediaTrackKind.Video, MediaCodec.Av1, 0, 0, 0, Side, Side, Convert.FromHexString(recordHex));

    /// <summary>Wraps a sequence header payload in an OBU.</summary>
    /// <param name="header">The header builder.</param>
    /// <returns>The OBU in hex.</returns>
    private static string SequenceUnit(Av1TestSequenceHeader header)
    {
        var payload = header.Build();
        return SequenceHeaderByte + Convert.ToHexString([(byte)payload.Length]) + Convert.ToHexString(payload);
    }
}
