// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Png;

/// <summary>Traverses validated IDAT or fdAT payloads without copying the compressed stream.</summary>
internal record struct PngCompressedCursor
{
    /// <summary>The current compressed chunk without its APNG sequence number, if any.</summary>
    private PngChunk _chunk;

    /// <summary>The number of bytes already read from the current payload.</summary>
    private int _consumed;

    /// <summary>The number of payload bytes after the current chunk.</summary>
    private int _following;

    /// <summary>Initializes a new instance of the <see cref="PngCompressedCursor"/> struct.</summary>
    /// <param name="first">The first compressed chunk, excluding a frame sequence number.</param>
    /// <param name="compressedLength">The total compressed length of the validated member.</param>
    internal PngCompressedCursor(PngChunk first, int compressedLength)
    {
        _chunk = first;
        _following = compressedLength - _chunk.Length;
    }

    /// <summary>Gets whether the current payload has unread bytes.</summary>
    internal readonly bool HasPayload => _consumed != _chunk.Length;

    /// <summary>Gets the unread bytes in the current payload.</summary>
    /// <param name="source">The validated encoded file.</param>
    /// <returns>The unread part of the compressed payload.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly ReadOnlySpan<byte> Current(ReadOnlySpan<byte> source) =>
        source.Slice(_chunk.Offset + _consumed, _chunk.Length - _consumed);

    /// <summary>Consumes bytes from the current payload and skips empty chunks.</summary>
    /// <param name="count">The number of bytes consumed.</param>
    /// <param name="source">The validated encoded file.</param>
    /// <param name="cancellationToken">Cancels traversal.</param>
    internal void Advance(int count, ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        _consumed += count;
        while (!HasPayload && _following != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _chunk = _chunk.Type == PngChunk.ImageData ? _chunk.NextImageData(source) : NextFrameData(source, cancellationToken);
            _consumed = 0;
            _following -= _chunk.Length;
        }
    }

    /// <summary>Finds the next previously validated frame payload without its sequence number.</summary>
    /// <param name="source">The validated encoded file.</param>
    /// <param name="cancellationToken">Cancels chunk traversal.</param>
    /// <returns>The compressed payload location.</returns>
    private readonly PngChunk NextFrameData(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var position = _chunk.Offset + _chunk.Length + sizeof(uint);
        var chunk = PngChunk.ReadValidated(source, ref position, cancellationToken);
        while (chunk.Type != PngAnimationReader.FrameData)
        {
            chunk = PngChunk.ReadValidated(source, ref position, cancellationToken);
        }

        return chunk with { Offset = chunk.Offset + sizeof(uint), Length = chunk.Length - sizeof(uint) };
    }
}
