// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Mjpeg;

/// <summary>Writes QuickTime Motion JPEG samples from separately compressed JPEG pictures or fields.</summary>
public static class QuickTimeMotionJpeg
{
    /// <summary>Writes one <c>mjpa</c> sample, preserving the supplied JPEG markers and byte stuffing.</summary>
    /// <param name="first">A standalone eight-bit baseline grayscale or YCbCr JPEG containing one scan.</param>
    /// <param name="second">The second JPEG in storage order, or an empty span for a progressive picture.</param>
    /// <param name="destination">Receives the complete sample. Its writable memory must not overlap either input.</param>
    /// <param name="cancellationToken">Cancels input validation and writing.</param>
    /// <remarks>Set the QuickTime visual sample entry to <c>mjpa</c> and set its field order to match the input.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void WriteA(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        MotionJpegSampleWriter.Write(first, second, false, destination, cancellationToken);

    /// <summary>Writes one <c>mjpb</c> sample without JPEG markers, byte stuffing or restart intervals.</summary>
    /// <param name="first">A standalone eight-bit baseline grayscale or YCbCr JPEG containing one scan without restart markers.</param>
    /// <param name="second">The second JPEG in storage order, or an empty span for a progressive picture.</param>
    /// <param name="destination">Receives the complete sample. Its writable memory must not overlap either input.</param>
    /// <param name="cancellationToken">Cancels input validation and writing.</param>
    /// <remarks>Set the QuickTime visual sample entry to <c>mjpb</c> and set its field order to match the input.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void WriteB(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        MotionJpegSampleWriter.Write(first, second, true, destination, cancellationToken);
}
