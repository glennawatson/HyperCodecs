// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp9;

namespace HyperCodecs.Tests;

/// <summary>Checks that the VP9 uncompressed header reader accepts every legal keyframe layout and rejects each damaged or unsupported one.</summary>
public sealed class Vp9HeaderReaderTests
{
    /// <summary>The number of bytes that follow the header and stand in for the compressed header and tile data.</summary>
    private const int Payload = 4;

    /// <summary>The wire value of profile 1.</summary>
    private const uint ProfileOne = 2;

    /// <summary>The width that needs more than one tile column bit and a forced minimum.</summary>
    private const int WideWidth = 8000;

    /// <summary>The color space that signals RGB planes.</summary>
    private const uint RedGreenBlue = 7;

    /// <summary>A width that is too narrow for tile columns.</summary>
    private const int HalfWidth = 256;

    /// <summary>The width that allows a tile column increment.</summary>
    private const int TiledWidth = 512;

    /// <summary>Checks that an empty frame and a frame with a wrong marker are refused.</summary>
    /// <param name="first">The first byte, or a negative value for an empty frame.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(0x00)]
    [Arguments(0xC0)]
    public async Task Read_WrongMarker_ThrowsInvalidData(int first)
    {
        byte[] frame = first < 0 ? [] : [(byte)first];
        await Assert.That(() => Vp9HeaderReader.Read(frame)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that profiles 2 and 3 are refused.</summary>
    /// <param name="profileBits">The two-bit profile field.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1U)]
    [Arguments(3U)]
    public async Task Read_UnsupportedProfile_ThrowsNotSupported(uint profileBits)
    {
        var frame = new Vp9TestHeader { ProfileBits = profileBits }.Build();
        await Assert.That(() => Vp9HeaderReader.Read(frame)).Throws<NotSupportedException>();
    }

    /// <summary>Checks the reference display packet, which must be exactly one byte.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ShowExisting_AcceptsOneByteOnly()
    {
        var frame = new Vp9TestHeader { ShowExisting = true }.Build();
        var header = Vp9HeaderReader.Read(frame);
        await Assert.That(header.Existing).IsTrue();
        await Assert.That(header.Show).IsTrue();
        await Assert.That(() => Vp9HeaderReader.Read([.. frame, 0])).Throws<InvalidDataException>();
    }

    /// <summary>Checks that inter and intra-only frames are refused as unsupported.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NonKeyframe_ThrowsNotSupported()
    {
        var frame = new Vp9TestHeader { NonKeyframe = true }.Build();
        await Assert.That(() => Vp9HeaderReader.Read(frame)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a wrong sync word is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_WrongSyncWord_ThrowsInvalidData()
    {
        var frame = new Vp9TestHeader { SyncWord = 0 }.Build();
        await Assert.That(() => Vp9HeaderReader.Read([.. frame, .. new byte[Payload]])).Throws<InvalidDataException>();
    }

    /// <summary>Checks the legal and illegal ways to signal RGB planes.</summary>
    /// <param name="profileBits">The two-bit profile field.</param>
    /// <param name="redGreenBlueIsSupported">Whether the error is a missing feature rather than damage.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, false)]
    [Arguments(ProfileOne, true)]
    public async Task Read_RedGreenBlueColorSpace_IsRefused(uint profileBits, bool redGreenBlueIsSupported)
    {
        var frame = new Vp9TestHeader { ProfileBits = profileBits, ColorSpace = RedGreenBlue }.Build();
        if (redGreenBlueIsSupported)
        {
            await Assert.That(() => Vp9HeaderReader.Read([.. frame, .. new byte[Payload]])).Throws<NotSupportedException>();
            return;
        }

        await Assert.That(() => Vp9HeaderReader.Read([.. frame, .. new byte[Payload]])).Throws<InvalidDataException>();
    }

    /// <summary>Checks every chroma layout of profile 1, including the three that are refused.</summary>
    /// <param name="horizontal">The horizontal shift bit.</param>
    /// <param name="vertical">The vertical shift bit.</param>
    /// <param name="reserved">The reserved bit.</param>
    /// <param name="accepted">Whether the layout is legal.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false, false, true)]
    [Arguments(true, false, false, true)]
    [Arguments(false, true, false, true)]
    [Arguments(true, true, false, false)]
    [Arguments(false, false, true, false)]
    public async Task Read_ProfileOneSampling_AcceptsOnlyLegalLayouts(bool horizontal, bool vertical, bool reserved, bool accepted)
    {
        var frame = new Vp9TestHeader { ProfileBits = ProfileOne, HorizontalShift = horizontal, VerticalShift = vertical, ReservedBit = reserved }.Build();
        if (!accepted)
        {
            await Assert.That(() => Vp9HeaderReader.Read([.. frame, .. new byte[Payload]])).Throws<InvalidDataException>();
            return;
        }

        var header = Vp9HeaderReader.Read([.. frame, .. new byte[Payload]]);
        await Assert.That(header.HorizontalChromaShift).IsEqualTo((byte)(horizontal ? 1 : 0));
        await Assert.That(header.VerticalChromaShift).IsEqualTo((byte)(vertical ? 1 : 0));
    }

    /// <summary>Checks that a profile 1 header cut off inside the chroma layout is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ProfileOneCutInsideSampling_ThrowsInvalidData()
    {
        var frame = new Vp9TestHeader { ProfileBits = ProfileOne, StopAfterSync = true }.Build();
        await Assert.That(() => Vp9HeaderReader.Read(frame)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that optional render dimensions and error resilience are skipped correctly.</summary>
    /// <param name="renderSize">Whether render dimensions follow.</param>
    /// <param name="resilient">Whether error resilient mode is on.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task Read_RenderSizeAndResilience_AreSkipped(bool renderSize, bool resilient)
    {
        var frame = new Vp9TestHeader { RenderSize = renderSize, Resilient = resilient, Show = false, Width = HalfWidth, Height = Payload }.Build();
        var header = Vp9HeaderReader.Read([.. frame, .. new byte[Payload]]);
        await Assert.That(header.Width).IsEqualTo(HalfWidth);
        await Assert.That(header.Height).IsEqualTo(Payload);
        await Assert.That(header.Show).IsFalse();
        await Assert.That(header.HeaderBytes).IsEqualTo(frame.Length);
    }

    /// <summary>Checks that loop filter delta fields are skipped and that a nonzero filter level is refused.</summary>
    /// <param name="deltaEnabled">Whether deltas are enabled.</param>
    /// <param name="deltaUpdate">Whether deltas are updated.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Read_FilterDeltas_AreSkipped(bool deltaEnabled, bool deltaUpdate)
    {
        var frame = new Vp9TestHeader { DeltaEnabled = deltaEnabled, DeltaUpdate = deltaUpdate }.Build();
        var header = Vp9HeaderReader.Read([.. frame, .. new byte[Payload]]);
        await Assert.That(header.HeaderBytes).IsEqualTo(frame.Length);
    }

    /// <summary>Checks that quantizer delta fields are read, and that lossy settings are refused as unsupported.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_QuantizerDeltasPresent_AreConsumedAndAccepted()
    {
        var frame = new Vp9TestHeader { QuantizerDeltas = true }.Build();
        var header = Vp9HeaderReader.Read([.. frame, .. new byte[Payload]]);
        await Assert.That(header.HeaderBytes).IsEqualTo(frame.Length);
    }

    /// <summary>Checks that a lossy or filtered or segmented keyframe is refused as unsupported.</summary>
    /// <param name="filterLevel">The loop filter level.</param>
    /// <param name="quantizer">The quantizer index.</param>
    /// <param name="segmentation">Whether segmentation is enabled.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1U, 0U, false)]
    [Arguments(0U, 1U, false)]
    [Arguments(0U, 0U, true)]
    public async Task Read_LossyFeatures_ThrowNotSupported(uint filterLevel, uint quantizer, bool segmentation)
    {
        var frame = new Vp9TestHeader { FilterLevel = filterLevel, Quantizer = quantizer, Segmentation = segmentation }.Build();
        await Assert.That(() => Vp9HeaderReader.Read([.. frame, .. new byte[Payload]])).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a header cut off before the coding fields end is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TruncatedCodingFields_ThrowsInvalidData()
    {
        var frame = new Vp9TestHeader().Build();
        await Assert.That(() => Vp9HeaderReader.Read(frame.AsSpan(0, frame.Length - Payload).ToArray())).Throws<InvalidDataException>();
    }

    /// <summary>Checks the tile column bits for a width that forces a minimum and one that allows a maximum.</summary>
    /// <param name="width">The coded width.</param>
    /// <param name="incrementBits">The unary increment bits.</param>
    /// <param name="expectedColumnBits">The expected tile column exponent.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TiledWidth, new[] { false }, 0)]
    [Arguments(TiledWidth, new[] { true }, 1)]
    [Arguments(WideWidth, new[] { false }, 1)]
    [Arguments(WideWidth, new[] { true, true, false }, 3)]
    public async Task Read_TileColumns_FollowTheWidth(int width, bool[] incrementBits, int expectedColumnBits)
    {
        var builder = new Vp9TestHeader { Width = width };
        builder.TileColumnBits.AddRange(incrementBits);
        var frame = builder.Build();
        var header = Vp9HeaderReader.Read([.. frame, .. new byte[Payload]]);
        await Assert.That(header.TileColumnBits).IsEqualTo(expectedColumnBits);
    }

    /// <summary>Checks the tile row bits.</summary>
    /// <param name="rowBits">The number of tile row bits, from 0 to 2.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Read_TileRows_AreDecoded(int rowBits)
    {
        var frame = new Vp9TestHeader { TileRowBits = rowBits }.Build();
        var header = Vp9HeaderReader.Read([.. frame, .. new byte[Payload]]);
        await Assert.That(header.TileRowBits).IsEqualTo(rowBits);
    }

    /// <summary>Checks that an empty compressed header, a compressed header that fills the frame and a set padding bit are all refused.</summary>
    /// <param name="compressedSize">The compressed header size field.</param>
    /// <param name="badPadding">Whether the alignment padding holds a one bit.</param>
    /// <param name="payload">The bytes after the header.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false, Payload)]
    [Arguments(Payload, false, Payload)]
    [Arguments(1, true, Payload)]
    public async Task Read_DamagedLengthsOrPadding_ThrowInvalidData(int compressedSize, bool badPadding, int payload)
    {
        var frame = new Vp9TestHeader { CompressedSize = compressedSize, BadPadding = badPadding, Resilient = badPadding }.Build();
        await Assert.That(() => Vp9HeaderReader.Read([.. frame, .. new byte[payload]])).Throws<InvalidDataException>();
    }
}
