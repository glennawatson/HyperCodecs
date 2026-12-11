// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Exercises truncated and bit-flipped MPEG-1 and MPEG-2 pictures, random slice data and random configuration.</summary>
public sealed partial class MpegVideoDecoderFuzzTests
{
    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per property.</summary>
    private const int Cases = 512;

    /// <summary>The most bytes of random slice data tried.</summary>
    private const int LongestRandomSlice = 160;

    /// <summary>The width and height declared for the track.</summary>
    private const int Side = 16;

    /// <summary>The first slice start code value.</summary>
    private const byte FirstSliceMarker = 1;

    /// <summary>The last slice start code value.</summary>
    private const byte LastSliceMarker = 0xAF;

    /// <summary>Checks that one damaged picture in a clip only ever gives whole frames or a format error.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("avi-mpeg2.avi")]
    [Arguments("avi-mpeg1-alaw.avi")]
    public async Task Decode_DamagedPicture_GivesWholeFramesOrAFormatError(string name) =>
        await Assert.That(MpegVideoFuzzChecks.SampleDamagedPictures(name, Seed, Cases)).IsGreaterThan(0);

    /// <summary>Checks that random bytes in place of the slice data only ever give whole frames or a format error.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("avi-mpeg2.avi")]
    [Arguments("avi-mpeg1-alaw.avi")]
    public async Task Decode_RandomSliceData_GivesWholeFramesOrAFormatError(string name)
    {
        var clip = MpegVideoTestPackets.Read(name, out var track);
        var rejected = 0;
        Gen.Select(Gen.Int[0, clip.Count - 1], Gen.Byte[FirstSliceMarker, LastSliceMarker], Gen.Byte.Array[0, LongestRandomSlice], static (picture, row, data) => new RandomSlice(picture, row, data))
            .Sample(
                slice =>
                {
                    var outcome = DecodeAfterHeaders(track, clip, slice);
                    rejected += outcome == MpegVideoFuzzOutcome.Rejected ? 1 : 0;
                    return outcome != MpegVideoFuzzOutcome.Broken;
                },
                seed: Seed,
                iter: Cases,
                threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Checks that random configuration bytes only ever give a decoder or a format error.</summary>
    /// <param name="codec">The codec of the track.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MediaCodec.Mpeg1Video)]
    [Arguments(MediaCodec.Mpeg2Video)]
    public async Task Create_RandomConfiguration_GivesADecoderOrAFormatError(MediaCodec codec)
    {
        var rejected = 0;
        Gen.Byte.Array[0, LongestRandomSlice].Sample(
            data =>
            {
                byte[] configuration = [0, 0, 1, 0xB3, .. data];
                var outcome = MpegVideoFuzzChecks.Decode(new(0, MediaTrackKind.Video, codec, 0, 0, 0, Side, Side, configuration), configuration);
                rejected += outcome == MpegVideoFuzzOutcome.Rejected ? 1 : 0;
                return outcome != MpegVideoFuzzOutcome.Broken;
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Decodes a clip up to a picture, whose slice data is replaced by random bytes.</summary>
    /// <param name="track">The video track.</param>
    /// <param name="clip">The pictures.</param>
    /// <param name="slice">The picture to change and its new slice.</param>
    /// <returns>The outcome of the changed picture, or broken if an earlier unchanged picture broke.</returns>
    private static MpegVideoFuzzOutcome DecodeAfterHeaders(MediaTrack track, List<byte[]> clip, RandomSlice slice)
    {
        using var decoder = Required.Value(VideoDecoders.Create(track));
        for (var index = 0; index < slice.Picture; index++)
        {
            if (MpegVideoFuzzChecks.DecodePacket(decoder, clip[index]) == MpegVideoFuzzOutcome.Broken)
            {
                return MpegVideoFuzzOutcome.Broken;
            }
        }

        var headers = HeadersBeforeFirstSlice(clip[slice.Picture]);
        return MpegVideoFuzzChecks.DecodePacket(decoder, [.. headers, 0, 0, 1, slice.Row, .. slice.Data]);
    }

    /// <summary>Finds the bytes of a picture packet that come before its first slice start code.</summary>
    /// <param name="data">The picture packet.</param>
    /// <returns>The sequence, group and picture headers.</returns>
    private static byte[] HeadersBeforeFirstSlice(byte[] data)
    {
        ReadOnlySpan<byte> prefix = [0, 0, 1];
        var start = 0;
        while (start < data.Length)
        {
            var found = data.AsSpan(start).IndexOf(prefix);
            if (found < 0 || start + found + prefix.Length >= data.Length)
            {
                break;
            }

            var index = start + found;
            if (data[index + prefix.Length] is >= FirstSliceMarker and <= LastSliceMarker)
            {
                return data.AsSpan(0, index).ToArray();
            }

            start = index + 1;
        }

        return data;
    }

    /// <summary>A picture whose slice data is random.</summary>
    /// <param name="Picture">The picture to change.</param>
    /// <param name="Row">The slice start code value.</param>
    /// <param name="Data">The slice bytes.</param>
    private readonly record struct RandomSlice(int Picture, byte Row, byte[] Data);
}
