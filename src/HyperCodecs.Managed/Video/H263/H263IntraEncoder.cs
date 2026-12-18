// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Video.H263;

/// <summary>Writes independent baseline H.263 pictures as an elementary stream.</summary>
public static class H263IntraEncoder
{
    /// <summary>Appends fixed-size 4:2:0 pictures in playback order at the standard H.263 picture clock.</summary>
    /// <param name="frames">At least one packed eight-bit picture. The size must be a fixed H.263 format and cannot change.</param>
    /// <param name="quantizer">The quantizer code, from 1 to 31.</param>
    /// <param name="destination">The writer receiving the elementary stream.</param>
    /// <param name="cancellationToken">Cancels encoding. The destination may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The writer or a frame is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A frame or the quantizer does not fit the fixed baseline format.</exception>
    public static void Encode(ReadOnlySpan<VideoFrame> frames, int quantizer, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfLessThan(frames.Length, 1, nameof(frames));
        H263PictureWriter.ValidateQuantizer(quantizer);
        cancellationToken.ThrowIfCancellationRequested();
        var formatCode = ValidateFrames(frames, cancellationToken);
        for (var index = 0; index < frames.Length; index++)
        {
            var picture = new H263PictureToEncode(frames[index], null, null, H263SourceFormat.FromCode(formatCode), new(unchecked((byte)index), default), quantizer, default);
            H263PictureWriter.Write(picture, destination, cancellationToken);
        }
    }

    /// <summary>Checks the sequence before emitting any picture headers.</summary>
    /// <param name="frames">The source frames in playback order.</param>
    /// <param name="cancellationToken">Cancels frame validation.</param>
    /// <returns>The fixed H.263 format code for the frames.</returns>
    /// <exception cref="ArgumentNullException">A frame is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A size or sample layout is unsupported.</exception>
    private static int ValidateFrames(ReadOnlySpan<VideoFrame> frames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frames[0]);
        var width = frames[0].Width;
        var height = frames[0].Height;
        var formatCode = H263Format.FindCode(width, height);
        ArgumentOutOfRangeException.ThrowIfZero(formatCode, nameof(frames));
        foreach (var frame in frames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            H263PictureWriter.ValidateFrame(frame, width, height, nameof(frames));
        }

        return formatCode;
    }
}
