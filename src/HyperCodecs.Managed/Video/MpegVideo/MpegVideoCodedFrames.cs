// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Owns the padded reconstruction surfaces and the two active reference pictures.</summary>
internal sealed class MpegVideoCodedFrames
{
    /// <summary>The two possible references plus the current picture.</summary>
    private const int SurfaceCount = 3;

    /// <summary>Surfaces no longer used for prediction.</summary>
    private readonly Stack<VideoFrame> _available = new(SurfaceCount);

    /// <summary>The earlier anchor when decoding a bidirectional picture.</summary>
    private VideoFrame? _older;

    /// <summary>The most recently decoded anchor.</summary>
    private VideoFrame? _newer;

    /// <summary>Copies the display rectangle from the coded surface, excluding macroblock padding.</summary>
    /// <param name="source">The reconstructed surface with its reference padding.</param>
    /// <param name="destination">The packed frame exposed to the caller.</param>
    /// <param name="cancellationToken">Cancels while copying the display rectangle.</param>
    internal static void CopyVisible(VideoFrame source, VideoFrame destination, CancellationToken cancellationToken)
    {
        CopyPlane(source.Y, source.Width, destination.Y, destination.Width, cancellationToken);
        CopyPlane(source.U, source.ChromaWidth, destination.U, destination.ChromaWidth, cancellationToken);
        CopyPlane(source.V, source.ChromaWidth, destination.V, destination.ChromaWidth, cancellationToken);
    }

    /// <summary>Gets the reference pictures as seen from one position in decode order.</summary>
    /// <param name="type">The prediction scheme of the picture being decoded.</param>
    /// <returns>The forward anchor for a P-picture, both anchors for a B-picture.</returns>
    internal MpegVideoReferences GetReferences(MpegVideoPictureType type) =>
        type == MpegVideoPictureType.Bidirectional ? new(_older, _newer, null) : new(_newer, null, null);

    /// <summary>Gets a surface with every coded sample, including samples outside the display rectangle.</summary>
    /// <param name="sequence">The macroblock grid and chroma sampling.</param>
    /// <returns>A reusable or newly allocated coded surface.</returns>
    internal VideoFrame Rent(MpegVideoSequence sequence)
    {
        var width = sequence.Columns * MpegVideoSequence.MacroblockSide;
        var height = sequence.Rows * MpegVideoSequence.MacroblockSide;
        while (_available.TryPop(out var frame))
        {
            if (frame.Width == width && frame.Height == height && frame.HorizontalChromaShift == sequence.HorizontalShift && frame.VerticalChromaShift == sequence.VerticalShift)
            {
                return frame;
            }
        }

        return new(width, height, 0, sequence.HorizontalShift, sequence.VerticalShift);
    }

    /// <summary>Retains an anchor for future predictions or releases a disposable B-picture.</summary>
    /// <param name="frame">The completely decoded surface.</param>
    /// <param name="type">Whether the picture supplies a prediction reference.</param>
    internal void Commit(VideoFrame frame, MpegVideoPictureType type)
    {
        if (type is MpegVideoPictureType.Bidirectional or MpegVideoPictureType.ConstantCoefficientsOnly)
        {
            Return(frame);
            return;
        }

        Return(_older);
        _older = _newer;
        _newer = frame;
    }

    /// <summary>Returns a surface that will not be used in later predictions.</summary>
    /// <param name="frame">The unused surface, if present.</param>
    internal void Return(VideoFrame? frame)
    {
        if (frame is not null)
        {
            _available.Push(frame);
        }
    }

    /// <summary>Forgets the current anchors while retaining their storage for reuse.</summary>
    internal void Reset()
    {
        Return(_older);
        Return(_newer);
        _older = null;
        _newer = null;
    }

    /// <summary>Copies one component into a packed plane.</summary>
    /// <param name="source">The source component, including padding.</param>
    /// <param name="stride">The padded row stride.</param>
    /// <param name="destination">The packed destination component.</param>
    /// <param name="width">The number of visible samples in a row.</param>
    /// <param name="cancellationToken">Cancels before copying a row.</param>
    private static void CopyPlane(ReadOnlySpan<byte> source, int stride, Span<byte> destination, int width, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (stride == width)
        {
            source[..destination.Length].CopyTo(destination);
            return;
        }

        while (!destination.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            source[..width].CopyTo(destination);
            source = source[stride..];
            destination = destination[width..];
        }
    }
}
