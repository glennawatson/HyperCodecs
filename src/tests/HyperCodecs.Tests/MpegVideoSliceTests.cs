// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests how a slice names its row and its macroblock addresses, and what it does with gaps between them.</summary>
public sealed class MpegVideoSliceTests
{
    /// <summary>The side of the test sequences.</summary>
    private const int Side = 32;

    /// <summary>The height of a tall sequence, which needs extra bits for the slice row.</summary>
    private const int TallHeight = 2_816;

    /// <summary>The frames a second.</summary>
    private const int Rate = 25;

    /// <summary>A start code position that does not fit in seven bits.</summary>
    private const byte FarRow = 0x81;

    /// <summary>A start code position of a row that is in range.</summary>
    private const byte NearRow = 5;

    /// <summary>The row that the near position and an extension of five give.</summary>
    private const int ExtendedRow = 644;

    /// <summary>The last address that a slice in the address tests may reach.</summary>
    private const int Limit = 100;

    /// <summary>A last address that the escape in the tests passes.</summary>
    private const int ShortLimit = 20;

    /// <summary>The address the tests start from.</summary>
    private const int NoAddress = -1;

    /// <summary>The address that follows an escape and a one-step increment from no address.</summary>
    private const int AfterEscape = 33;

    /// <summary>The bytes of a stuffing code and then a one-step increment, padded.</summary>
    private static readonly byte[] StuffedAddress = [0x01, 0xF0];

    /// <summary>The bytes of an escape and then a one-step increment, padded.</summary>
    private static readonly byte[] EscapedAddress = [0x01, 0x10];

    /// <summary>The bytes of three extension bits that say five.</summary>
    private static readonly byte[] FiveExtension = [0xA0];

    /// <summary>Checks that a row in a tall MPEG-2 sequence takes its high bits from the slice data, and that a start code position out of range is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRow_TallSequence_AddsTheExtensionBits()
    {
        await Assert.That(RowOf(NearRow, TallHeight, true, FiveExtension)).IsEqualTo(ExtendedRow);
        await Assert.That(RowOf(NearRow, Side, true, FiveExtension)).IsEqualTo(NearRow - 1);
        await Assert.That(RowOf(NearRow, TallHeight, false, FiveExtension)).IsEqualTo(NearRow - 1);
        await Assert.That(static () => RowOf(FarRow, TallHeight, true, FiveExtension)).ThrowsExactly<InvalidDataException>();
    }

    /// <summary>Checks that MPEG-1 stuffing is skipped, and that an escape adds its increment and is refused past the end of the slice.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadAddress_StuffingAndEscape_AreStepped()
    {
        await Assert.That(AddressOf(StuffedAddress, false, NoAddress, Limit)).IsEqualTo(0);
        await Assert.That(AddressOf(EscapedAddress, true, NoAddress, Limit)).IsEqualTo(AfterEscape);
        await Assert.That(static () => AddressOf(EscapedAddress, true, NoAddress, ShortLimit)).ThrowsExactly<InvalidDataException>();
        await Assert.That(static () => AddressOf(StuffedAddress, false, NoAddress, 0)).ThrowsExactly<InvalidDataException>();
    }

    /// <summary>Checks which gaps and overlaps between macroblocks are refused.</summary>
    /// <param name="next">The next coded address.</param>
    /// <param name="covered">The next address not covered.</param>
    /// <param name="address">The previous coded address.</param>
    /// <param name="rowStart">The first address of the row.</param>
    /// <param name="predicted">Whether skipping is allowed.</param>
    /// <param name="outOfOrder">Whether the order is refused.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(4, 4, 3, 0, false, false)]
    [Arguments(3, 4, 3, 0, true, true)]
    [Arguments(6, 4, 3, 0, true, false)]
    [Arguments(6, 4, 3, 0, false, true)]
    [Arguments(6, 4, -1, 0, true, true)]
    public async Task IsOutOfOrder_Case_RefusesOverlapsAndForbiddenGaps(int next, int covered, int address, int rowStart, bool predicted, bool outOfOrder) =>
        await Assert.That(MpegVideoSliceAddresses.IsOutOfOrder(next, covered, address, rowStart, predicted)).IsEqualTo(outOfOrder);

    /// <summary>Checks that a skipped macroblock of a B picture with no earlier motion vector is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteSkipped_BPictureWithoutAMotionVector_ThrowsInvalidData() =>
        await Assert.That(static () => SkipFirstOfBPicture()).ThrowsExactly<InvalidDataException>();

    /// <summary>Reads a slice row.</summary>
    /// <param name="marker">The start code position.</param>
    /// <param name="height">The height of the sequence.</param>
    /// <param name="mpeg2">Whether the sequence is MPEG-2.</param>
    /// <param name="data">The slice data.</param>
    /// <returns>The row.</returns>
    private static int RowOf(byte marker, int height, bool mpeg2, byte[] data)
    {
        var bits = new MostSignificantBitReader(data);
        return MpegVideoSliceAddresses.ReadRow(ref bits, marker, new(Side, height, ChromaSampling.Yuv420, true, mpeg2, false, new(default, Rate, 1)));
    }

    /// <summary>Reads a macroblock address.</summary>
    /// <param name="data">The slice data.</param>
    /// <param name="mpeg2">Whether the sequence is MPEG-2.</param>
    /// <param name="address">The previous address.</param>
    /// <param name="limit">The first address out of range.</param>
    /// <returns>The address.</returns>
    private static int AddressOf(byte[] data, bool mpeg2, int address, int limit)
    {
        var bits = new MostSignificantBitReader(data);
        return MpegVideoSliceAddresses.ReadAddress(ref bits, mpeg2, address, limit, CancellationToken.None);
    }

    /// <summary>Skips the first macroblock of a B picture that has no motion yet.</summary>
    private static void SkipFirstOfBPicture()
    {
        var sequence = new MpegVideoSequence(Side, Side, ChromaSampling.Yuv420, true, false, false, new(default, Rate, 1));
        var plan = new MpegVideoSlicePlan(sequence, new(MpegVideoPictureType.Bidirectional, 0, default, default), MpegVideoPictureCoding.Frame, default);
        MpegVideoMotionState motion = default;
        MpegVideoSlice.WriteSkipped(new(Side, Side, 0), plan, ref motion, 0, 1, CancellationToken.None);
    }
}
