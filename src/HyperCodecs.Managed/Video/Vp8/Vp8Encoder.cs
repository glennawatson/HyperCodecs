// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Video.Vp8;

/// <summary>Writes standalone lossy VP8 keyframes with fixed quantization and no loop filter.</summary>
public static class Vp8Encoder
{
    /// <summary>The largest visible dimension in the RFC 6386 frame header.</summary>
    private const int MaximumDimension = (1 << 14) - 1;

    /// <summary>Appends a shown version-0 VP8 keyframe with no container, using RFC 6386 intra coding.</summary>
    /// <param name="planes">The exact unpadded 8-bit Y, Cb, and Cr planes in BT.601 4:2:0 order.</param>
    /// <param name="destination">The buffer writer that receives the VP8 payload.</param>
    /// <param name="cancellationToken">Cancels encoding; the destination may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dimension, plane length, or the first partition length cannot be represented.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static void EncodeKeyFrame(LumaChromaPlanes planes, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        Validate(planes);
        cancellationToken.ThrowIfCancellationRequested();

        var layout = Vp8EncoderLayout.Create(planes.Width, planes.Height);
        var capacity = Vp8EncoderHeader.Capacity(layout.MacroblockColumns * layout.MacroblockRows);
        var storage = ArrayPool<byte>.Shared.Rent(Math.Max(capacity, layout.ScratchLength));
        try
        {
            var partitionLength = Vp8EncoderHeader.WritePartition(storage.AsSpan(0, capacity), layout, cancellationToken);
            Vp8EncoderHeader.WritePrefix(destination, planes.Width, planes.Height, storage.AsSpan(0, partitionLength), cancellationToken);
            var bits = new Vp8BoolWriter(destination);
            Vp8EncoderResidual.Write(ref bits, planes, layout, storage.AsSpan(0, layout.ScratchLength), cancellationToken);
            _ = bits.Finish();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(storage);
        }
    }

    /// <summary>Checks the 14-bit dimensions and exact packed 4:2:0 plane lengths.</summary>
    /// <param name="planes">The input to validate before writing the frame.</param>
    /// <exception cref="ArgumentOutOfRangeException">A dimension or a plane length is out of range.</exception>
    private static void Validate(LumaChromaPlanes planes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(planes.Width, nameof(planes));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(planes.Height, nameof(planes));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(planes.Width, MaximumDimension, nameof(planes));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(planes.Height, MaximumDimension, nameof(planes));
        ArgumentOutOfRangeException.ThrowIfNotEqual(planes.Y.Length, planes.Width * planes.Height, nameof(planes));
        var chromaLength = planes.ChromaWidth * planes.ChromaHeight;
        ArgumentOutOfRangeException.ThrowIfNotEqual(planes.U.Length, chromaLength, nameof(planes));
        ArgumentOutOfRangeException.ThrowIfNotEqual(planes.V.Length, chromaLength, nameof(planes));
    }
}
