// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Emf;

namespace HyperCodecs.Images;

/// <summary>Reads and renders Enhanced Metafile vector graphics.</summary>
public static class EmfImages
{
    /// <summary>Reads the dimensions of the recorded pixel bounds without replaying commands.</summary>
    /// <param name="source">The complete enhanced metafile.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The dimensions in pixels.</returns>
    /// <exception cref="InvalidDataException">The metafile header or bounds are invalid.</exception>
    public static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return EmfHeader.Read(source).Size;
    }

    /// <summary>Replays supported EMF drawing commands into packed top-down RGBA8, with untouched pixels transparent.</summary>
    /// <param name="source">The complete enhanced metafile.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel and separate from the input.</param>
    /// <param name="cancellationToken">Cancels parsing and replay.</param>
    /// <returns>The recorded pixel dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The buffer is too short.</exception>
    /// <exception cref="ArgumentException">The buffer overlaps the input.</exception>
    /// <exception cref="InvalidDataException">The metafile is malformed.</exception>
    /// <exception cref="NotSupportedException">A drawing operation is not supported.</exception>
    public static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var header = EmfHeader.Read(source);
        var length = header.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        if (source.Overlaps(destination[..length]))
        {
            throw new ArgumentException("The EMF output buffer overlaps the input.", nameof(destination));
        }

        EmfPlayback.Play(source, destination[..length], header, cancellationToken);
        return header.Size;
    }
}
