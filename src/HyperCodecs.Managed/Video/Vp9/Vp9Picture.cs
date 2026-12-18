// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.Vp9;

/// <summary>Stores an eight-bit lossless reference picture and its tile decoding workspace.</summary>
internal sealed class Vp9Picture
{
    /// <summary>The side of a mode-info cell in luma samples.</summary>
    internal const int CellSide = Vp9Tokens.Side << 1;

    /// <summary>The side of a superblock in mode-info cells.</summary>
    internal const int SuperblockSide = 8;

    /// <summary>The maximum coded luma sample count in VP9 level 6.2.</summary>
    private const int MaximumSamples = 35_651_584;

    /// <summary>The columns of skip, mode, coefficient and partition context.</summary>
    private readonly byte[] _left = new byte[Vp9NeighborContext.ByteCount(SuperblockSide, 0)];

    /// <summary>The padded Y, U and V samples, in that order.</summary>
    private byte[] _pixels = [];

    /// <summary>The rows of skip, mode, coefficient and partition context.</summary>
    private byte[] _above = [];

    /// <summary>Gets the number of mode-info columns.</summary>
    internal int Columns { get; private set; }

    /// <summary>Gets the number of mode-info rows.</summary>
    internal int Rows { get; private set; }

    /// <summary>Gets the coded sample width.</summary>
    internal int Width { get; private set; }

    /// <summary>Gets the coded sample height.</summary>
    internal int Height { get; private set; }

    /// <summary>Gets the horizontal chroma subsampling shift.</summary>
    internal int HorizontalChromaShift { get; private set; }

    /// <summary>Gets the vertical chroma subsampling shift.</summary>
    internal int VerticalChromaShift { get; private set; }

    /// <summary>Gets the above-neighbor contexts.</summary>
    internal Vp9NeighborContext Above => new(_above, (Columns + SuperblockSide - 1) & -SuperblockSide);

    /// <summary>Gets the left-neighbor contexts.</summary>
    internal Vp9NeighborContext Left => new(_left, SuperblockSide);

    /// <summary>Allocates or reuses storage for a new coded picture.</summary>
    /// <param name="header">The bounded frame header.</param>
    /// <exception cref="InvalidDataException">The picture exceeds the supported sample count.</exception>
    internal void Begin(Vp9FrameHeader header)
    {
        if ((long)header.Width * header.Height > MaximumSamples)
        {
            throw new InvalidDataException("The VP9 picture exceeds the maximum luma sample count.");
        }

        Width = header.Width;
        Height = header.Height;
        HorizontalChromaShift = header.HorizontalChromaShift;
        VerticalChromaShift = header.VerticalChromaShift;
        Columns = (Width + CellSide - 1) / CellSide;
        Rows = (Height + CellSide - 1) / CellSide;
        var lumaLength = Columns * Rows * CellSide * CellSide;
        var length = lumaLength + (ChromaLength(lumaLength) * Vp9NeighborContext.ChromaPlanes);
        if (_pixels.Length < length)
        {
            _pixels = GC.AllocateUninitializedArray<byte>(length);
        }

        var aboveBytes = Vp9NeighborContext.ByteCount((Columns + SuperblockSide - 1) & -SuperblockSide, HorizontalChromaShift);
        if (_above.Length < aboveBytes)
        {
            _above = new byte[aboveBytes];
        }
        else
        {
            _above.AsSpan(0, aboveBytes).Clear();
        }
    }

    /// <summary>Clears left contexts before entering the next superblock row in a tile.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void BeginSuperblockRow() => _left.AsSpan(0, Vp9NeighborContext.ByteCount(SuperblockSide, VerticalChromaShift)).Clear();

    /// <summary>Gets the padded samples of one coded plane.</summary>
    /// <param name="plane">The luma, Cb, or Cr plane index.</param>
    /// <returns>The plane's padded samples.</returns>
    internal Span<byte> Plane(int plane)
    {
        var lumaLength = Columns * Rows * CellSide * CellSide;
        var chromaLength = ChromaLength(lumaLength);
        return plane == 0 ? _pixels.AsSpan(0, lumaLength) : _pixels.AsSpan(lumaLength + ((plane - 1) * chromaLength), chromaLength);
    }

    /// <summary>Copies coded samples without the mode-info border padding.</summary>
    /// <param name="frame">The caller's display buffer.</param>
    /// <param name="cancellationToken">Cancels the row copies.</param>
    internal void Display(VideoFrame frame, CancellationToken cancellationToken)
    {
        CopyPlane(Plane(0), frame.Y, Columns * CellSide, Width, Height, cancellationToken);
        var chromaStride = (Columns * CellSide) >> HorizontalChromaShift;
        CopyPlane(Plane(1), frame.U, chromaStride, frame.ChromaWidth, frame.ChromaHeight, cancellationToken);
        CopyPlane(Plane(Vp9NeighborContext.ChromaRedPlane), frame.V, chromaStride, frame.ChromaWidth, frame.ChromaHeight, cancellationToken);
    }

    /// <summary>Releases the reusable storage when the decoder is disposed.</summary>
    internal void Release()
    {
        _pixels = [];
        _above = [];
    }

    /// <summary>Copies only the coded rows and columns from one samples plane.</summary>
    /// <param name="source">The padded source.</param>
    /// <param name="target">The contiguous coded samples.</param>
    /// <param name="stride">The source row stride.</param>
    /// <param name="width">The coded width.</param>
    /// <param name="height">The coded height.</param>
    /// <param name="cancellationToken">Cancels the row copies.</param>
    private static void CopyPlane(ReadOnlySpan<byte> source, Span<byte> target, int stride, int width, int height, CancellationToken cancellationToken)
    {
        if (stride == width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            source[..target.Length].CopyTo(target);
            return;
        }

        for (var row = 0; row < height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            source.Slice(row * stride, width).CopyTo(target.Slice(row * width, width));
        }
    }

    /// <summary>Gets the size of either padded chroma plane.</summary>
    /// <param name="lumaLength">The size of the padded luma plane.</param>
    /// <returns>The sample count after applying both subsampling shifts.</returns>
    private int ChromaLength(int lumaLength) => lumaLength >> (HorizontalChromaShift + VerticalChromaShift);
}
