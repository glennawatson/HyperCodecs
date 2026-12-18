// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs;

/// <summary>Decides from the result of one compression call whether a loop that drives a zlib encoder is done, needs another call, or is stuck.</summary>
internal static class ZlibEncoderProgress
{
    /// <summary>Checks whether a call left the encoder unable to continue: it needs something other than more output room, or it neither took nor gave a byte.</summary>
    /// <param name="status">The status of the call.</param>
    /// <param name="consumed">The bytes of input the call took.</param>
    /// <param name="written">The bytes of output the call gave.</param>
    /// <returns><see langword="true"/> when another call cannot make progress.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsStuck(OperationStatus status, int consumed, int written) =>
        status != OperationStatus.DestinationTooSmall || (consumed == 0 && written == 0);

    /// <summary>Throws when a call left the encoder stuck.</summary>
    /// <param name="status">The status of the call.</param>
    /// <param name="consumed">The bytes of input the call took.</param>
    /// <param name="written">The bytes of output the call gave.</param>
    /// <param name="message">The message of the exception.</param>
    /// <exception cref="InvalidOperationException">Another call cannot make progress.</exception>
    internal static void ThrowIfStuck(OperationStatus status, int consumed, int written, string message)
    {
        if (IsStuck(status, consumed, written))
        {
            throw new InvalidOperationException(message);
        }
    }

    /// <summary>Checks whether a call finished the block: all input is used and the encoder is done, or wants more input when the member is not ended.</summary>
    /// <param name="inputEmpty">Whether all the input has been consumed.</param>
    /// <param name="status">The status of the call.</param>
    /// <param name="final">Whether the call ended the member.</param>
    /// <returns><see langword="true"/> when the block is complete.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsComplete(bool inputEmpty, OperationStatus status, bool final) =>
        inputEmpty && (status == OperationStatus.Done || (!final && status == OperationStatus.NeedMoreData));
}
