// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Tests;

/// <summary>Tests how the loops that drive a zlib encoder read the result of a call.</summary>
public sealed class ZlibEncoderProgressTests
{
    /// <summary>The message the stuck encoder is reported with.</summary>
    private const string Message = "stuck";

    /// <summary>Checks which results leave the encoder stuck.</summary>
    /// <param name="status">The status of the call.</param>
    /// <param name="consumed">The bytes taken.</param>
    /// <param name="written">The bytes given.</param>
    /// <param name="stuck">Whether the encoder is stuck.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(OperationStatus.DestinationTooSmall, 1, 0, false)]
    [Arguments(OperationStatus.DestinationTooSmall, 0, 1, false)]
    [Arguments(OperationStatus.DestinationTooSmall, 0, 0, true)]
    [Arguments(OperationStatus.NeedMoreData, 1, 1, true)]
    [Arguments(OperationStatus.InvalidData, 1, 1, true)]
    [Arguments(OperationStatus.Done, 1, 1, true)]
    public async Task IsStuck_Result_IsStuckOnlyWithoutProgressOrRoom(OperationStatus status, int consumed, int written, bool stuck) =>
        await Assert.That(ZlibEncoderProgress.IsStuck(status, consumed, written)).IsEqualTo(stuck);

    /// <summary>Checks which results complete a block.</summary>
    /// <param name="inputEmpty">Whether the input is used up.</param>
    /// <param name="status">The status of the call.</param>
    /// <param name="final">Whether the call ended the member.</param>
    /// <param name="complete">Whether the block is complete.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, OperationStatus.Done, true, true)]
    [Arguments(true, OperationStatus.Done, false, true)]
    [Arguments(true, OperationStatus.NeedMoreData, false, true)]
    [Arguments(true, OperationStatus.NeedMoreData, true, false)]
    [Arguments(true, OperationStatus.DestinationTooSmall, false, false)]
    [Arguments(false, OperationStatus.Done, false, false)]
    public async Task IsComplete_Result_CompletesOnlyWhenTheInputIsUsedUp(bool inputEmpty, OperationStatus status, bool final, bool complete) =>
        await Assert.That(ZlibEncoderProgress.IsComplete(inputEmpty, status, final)).IsEqualTo(complete);

    /// <summary>Checks that a stuck encoder is reported with the given message and a working one is not.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ThrowIfStuck_StuckOrWorking_ThrowsOnlyWhenStuck()
    {
        ZlibEncoderProgress.ThrowIfStuck(OperationStatus.DestinationTooSmall, 1, 1, Message);
        await Assert.That(static () => ZlibEncoderProgress.ThrowIfStuck(OperationStatus.InvalidData, 1, 1, Message)).ThrowsExactly<InvalidOperationException>().WithMessage(Message);
    }
}
