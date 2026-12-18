// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Holds the context probabilities that follow a single slice across packets.</summary>
internal sealed class Ffv1SliceContext
{
    /// <summary>The maximum retained model bytes, bounded by the largest supported three-plane picture.</summary>
    private const int MaximumModelBytes = Ffv1SliceGrid.MaximumDimension * Ffv1SliceGrid.MaximumDimension * 3;

    /// <summary>The owned luma models.</summary>
    private byte[] _luma = [];

    /// <summary>The owned models shared by Cb and Cr.</summary>
    private byte[] _chroma = [];

    /// <summary>The count of valid luma model bytes since the most recent keyframe.</summary>
    private int _lumaCount;

    /// <summary>The count of valid chroma model bytes since the most recent keyframe.</summary>
    private int _chromaCount;

    /// <summary>Gets or sets the grid rectangle that owns these probabilities.</summary>
    internal Ffv1SliceRegion Region { get; set; }

    /// <summary>Forgets the models but retains their storage for the next keyframe.</summary>
    internal void Reset()
    {
        _lumaCount = 0;
        _chromaCount = 0;
    }

    /// <summary>Gets initialized probabilities for the current quantizer.</summary>
    /// <param name="set">The quantizer for the plane being decoded.</param>
    /// <param name="chroma">Whether the plane is Cb or Cr.</param>
    /// <param name="retainedBytes">The bytes currently retained across the decoder's model arrays.</param>
    /// <returns>The adaptive probability model for the plane.</returns>
    internal Span<byte> Prepare(Ffv1QuantizationSet set, bool chroma, ref int retainedBytes) =>
        chroma ? Prepare(set, ref _chroma, ref _chromaCount, ref retainedBytes) : Prepare(set, ref _luma, ref _lumaCount, ref retainedBytes);

    /// <summary>Gets the reusable scalar Rice models for a plane.</summary>
    /// <param name="set">The plane's quantizer.</param>
    /// <param name="chroma">Whether to use the shared Cb and Cr model.</param>
    /// <param name="retainedBytes">The model bytes currently retained by the decoder.</param>
    /// <returns>The initialized Rice models.</returns>
    internal Span<Ffv1RiceState> PrepareRice(Ffv1QuantizationSet set, bool chroma, ref int retainedBytes) =>
        chroma ? PrepareRice(set.ContextCount, ref _chroma, ref _chromaCount, ref retainedBytes) : PrepareRice(set.ContextCount, ref _luma, ref _lumaCount, ref retainedBytes);

    /// <summary>Initializes just the probabilities that are not already live.</summary>
    /// <param name="set">The selected quantization set.</param>
    /// <param name="storage">The reusable state bytes.</param>
    /// <param name="initialized">The count of live state bytes.</param>
    /// <param name="retainedBytes">The bytes currently retained across the decoder's model arrays.</param>
    /// <returns>The range of probabilities selected by the current set.</returns>
    private static Span<byte> Prepare(Ffv1QuantizationSet set, ref byte[] storage, ref int initialized, ref int retainedBytes)
    {
        var count = set.StateBytes;
        if (count <= initialized)
        {
            return storage.AsSpan(0, count);
        }

        if (storage.Length < count)
        {
            Grow(ref storage, count, ref retainedBytes);
        }

        var added = storage.AsSpan(initialized, count - initialized);
        if (set.InitialStates is { } custom)
        {
            custom.AsSpan(initialized, added.Length).CopyTo(added);
        }
        else
        {
            added.Fill(Ffv1RangeStates.Initial);
        }

        initialized = count;
        return storage.AsSpan(0, count);
    }

    /// <summary>Initializes only the Rice contexts that have not been used since the last keyframe.</summary>
    /// <param name="count">The number of contexts used by the current quantizer.</param>
    /// <param name="storage">The reusable state bytes.</param>
    /// <param name="initialized">The number of live bytes.</param>
    /// <param name="retainedBytes">The model bytes currently retained by the decoder.</param>
    /// <returns>The initialized Rice models.</returns>
    private static Span<Ffv1RiceState> PrepareRice(int count, ref byte[] storage, ref int initialized, ref int retainedBytes)
    {
        var stride = Unsafe.SizeOf<Ffv1RiceState>();
        var bytes = count * stride;
        if (storage.Length < bytes)
        {
            Grow(ref storage, bytes, ref retainedBytes);
        }

        var contexts = MemoryMarshal.Cast<byte, Ffv1RiceState>(storage.AsSpan(0, bytes));
        if (bytes > initialized)
        {
            contexts[(initialized / stride)..].Fill(Ffv1RiceState.Initial);
            initialized = bytes;
        }

        return contexts;
    }

    /// <summary>Grows stored slice model capacity without letting a large grid oversubscribe memory.</summary>
    /// <param name="storage">The current state's array.</param>
    /// <param name="count">The new model byte count.</param>
    /// <param name="retainedBytes">The bytes currently retained across the decoder's model arrays.</param>
    /// <exception cref="InvalidDataException">The slice models exceed the per-decoder resource limit.</exception>
    private static void Grow(ref byte[] storage, int count, ref int retainedBytes)
    {
        var added = count - storage.Length;
        if (added > MaximumModelBytes - retainedBytes)
        {
            throw new InvalidDataException("The FFV1 track requires too much retained slice state.");
        }

        Array.Resize(ref storage, count);
        retainedBytes += added;
    }
}
