// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that slice data with one value that is out of range is refused with the message for that value, in both engines.</summary>
public sealed class H264DamagedSyntaxTests
{
    /// <summary>The mb_type of a B slice macroblock with four sub-macroblocks.</summary>
    private const int BidirectionalEightByEight = 22;

    /// <summary>A sub_mb_type that is not defined for B slices.</summary>
    private const int BeyondSubType = 13;

    /// <summary>A skip run longer than any picture.</summary>
    private const int LongRun = 100_000;

    /// <summary>A number one more than the largest signed one.</summary>
    private const uint Beyond = 0x8000_0000;

    /// <summary>A reference index beyond the active references.</summary>
    private const int BeyondReference = 50;

    /// <summary>Checks that a sub-macroblock type that does not exist is refused.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_BidirectionalSubTypeBeyondTheTable_IsRefused(bool interlaced)
    {
        var bits = new H264BitWriter();
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(BidirectionalEightByEight);
        bits.WriteUnsignedExponentialGolomb(BeyondSubType);
        await Assert.That(Message(interlaced, H264TestSlice.BidirectionalType, bits)).IsEqualTo("An H.264 sub-macroblock type is not valid.");
    }

    /// <summary>Checks that a skip run that is longer than the picture is refused.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_SkipRunLongerThanThePicture_IsRefused(bool interlaced)
    {
        var bits = new H264BitWriter();
        bits.WriteUnsignedExponentialGolomb(LongRun);
        await Assert.That(Message(interlaced, H264TestSlice.PredictedType, bits)).IsEqualTo(interlaced ? "An H.264 skip run is not valid." : "An H.264 slice has more macroblocks than the picture.");
    }

    /// <summary>Checks that a reference index beyond the active references is refused.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_ReferenceIndexBeyondTheReferences_IsRefused(bool interlaced)
    {
        var bits = new H264BitWriter();
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(BeyondReference);
        await Assert.That(Message(interlaced, H264TestSlice.PredictedType, bits)).IsEqualTo("An H.264 reference index is not valid.");
    }

    /// <summary>Checks that a skip run and a reference index too large for a signed number are refused by the full engine.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_NumbersBeyondTheSignedRange_AreRefused()
    {
        var run = new H264BitWriter();
        run.WriteUnsignedExponentialGolomb(Beyond);
        await Assert.That(Message(true, H264TestSlice.PredictedType, run)).IsEqualTo("An H.264 skip run is not valid.");
        var reference = new H264BitWriter();
        reference.WriteUnsignedExponentialGolomb(0);
        reference.WriteUnsignedExponentialGolomb(0);
        reference.WriteUnsignedExponentialGolomb(Beyond);
        await Assert.That(Message(true, H264TestSlice.PredictedType, reference)).IsEqualTo("An H.264 reference index is not valid.");
    }

    /// <summary>Decodes a slice whose data is the bits and gives the message of the refusal.</summary>
    /// <param name="interlaced">Whether the stream is interlaced.</param>
    /// <param name="sliceType">The slice type.</param>
    /// <param name="bits">The bits of the slice data.</param>
    /// <returns>The message, or <see langword="null"/> when the slice decoded.</returns>
    private static string? Message(bool interlaced, int sliceType, H264BitWriter bits)
    {
        try
        {
            H264GarbageSliceTests.Decode(new(interlaced, false, true, false, 0), sliceType, false, 0, bits.FinishWithStopBit());
            return null;
        }
        catch (InvalidDataException exception)
        {
            return exception.Message;
        }
    }
}
