// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests the picture header of the classic, fixed form of H.263.</summary>
public sealed class H263ClassicHeaderTests
{
    /// <summary>The source format code of QCIF.</summary>
    private const int QcifCode = 2;

    /// <summary>The quantizer of the test headers.</summary>
    private const int Quantizer = 8;

    /// <summary>The bytes of room for a header.</summary>
    private const int Room = 16;

    /// <summary>The byte that sets the picture extra information bit, the second bit after the start.</summary>
    private const byte ExtraInformationBit = 0x40;

    /// <summary>The first bytes of a QCIF intra picture header up to its last byte, which holds the picture extra information bit.</summary>
    private static readonly byte[] Start = [0x00, 0x00, 0x80, 0x02, 0x08, 0x02];

    /// <summary>Checks that a header with a set extra information bit that runs out of data is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ExtraInformationBeyondTheEnd_ThrowsInvalidData() =>
        await Assert.That(static () => Read([.. Start, ExtraInformationBit])).ThrowsExactly<InvalidDataException>();

    /// <summary>Checks that a header with no extra information is read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NoExtraInformation_GivesTheHeader() =>
        await Assert.That(Read([.. Start, 0x00])).IsFalse();

    /// <summary>Checks that a predicted picture in the fixed form can not resample its reference.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CanResampleReference_PredictedPictureWithTheFixedHeader_IsFalse() =>
        await Assert.That(Read([0x00, 0x00, 0x80, 0x02, 0x0A, 0x02, 0x00])).IsFalse();

    /// <summary>Checks that the optional modes of a predicted picture are written and read back.</summary>
    /// <param name="mode">The motion mode.</param>
    /// <param name="advanced">Whether advanced prediction is used.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(H263MotionMode.Bounded, false)]
    [Arguments(H263MotionMode.Unrestricted, false)]
    [Arguments(H263MotionMode.Bounded, true)]
    [Arguments(H263MotionMode.Unrestricted, true)]
    public async Task Write_OptionalModes_AreReadBack(H263MotionMode mode, bool advanced)
    {
        var (readMode, readAdvanced) = WriteAndRead(mode, advanced);
        await Assert.That(readMode).IsEqualTo(mode);
        await Assert.That(readAdvanced).IsEqualTo(advanced);
    }

    /// <summary>Reads a header and says whether it can resample its reference.</summary>
    /// <param name="data">The header bytes.</param>
    /// <returns>Whether the header can resample its reference picture.</returns>
    private static bool Read(byte[] data)
    {
        var bits = new MostSignificantBitReader(data);
        return H263PictureHeader.Read(ref bits, default, CancellationToken.None).CanResampleReference;
    }

    /// <summary>Writes a predicted picture header with the modes and reads it back.</summary>
    /// <param name="mode">The motion mode.</param>
    /// <param name="advanced">Whether advanced prediction is used.</param>
    /// <returns>The mode and the advanced prediction flag that were read.</returns>
    private static (H263MotionMode Mode, bool Advanced) WriteAndRead(H263MotionMode mode, bool advanced)
    {
        Span<byte> buffer = stackalloc byte[Room];
        var writer = new MostSignificantBitWriter(buffer);
        H263PictureHeader.Write(ref writer, H263SourceFormat.FromCode(QcifCode), new(0, default), Quantizer, true, new(mode, false) { UsesAdvancedPrediction = advanced });
        _ = writer.Complete();
        var bits = new MostSignificantBitReader(buffer);
        var header = H263PictureHeader.ReadFixed(ref bits, default);
        return (header.Options.MotionMode, header.Options.UsesAdvancedPrediction);
    }
}
