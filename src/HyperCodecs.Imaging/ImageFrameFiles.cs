// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Reads frames from image files and writes them back, in any format the core package reads or writes. File bytes go through arrays
/// rented from the shared pool, and frames decode straight into their own pixels.
/// </summary>
public static class ImageFrameFiles
{
    /// <summary>Encodes a frame as straight RGBA in a format.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="format">The format.</param>
    /// <param name="destination">Where the encoded bytes go.</param>
    /// <param name="cancellationToken">Cancels the conversion and encoding.</param>
    public static void Encode(ImageFrame frame, ImageFileFormat format, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(destination);
        var pixels = frame.Pixels;
        var straight = ArrayPool<byte>.Shared.Rent(pixels.Length);
        try
        {
            var span = straight.AsSpan(0, pixels.Length);
            frame.CopyStraightTo(span, cancellationToken);
            ImageEncoders.Encode(format, span, frame.Size, destination, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(straight);
        }
    }

    /// <summary>Reads and decodes an image file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="cancellationToken">Cancels reading and decoding.</param>
    /// <returns>The frame, which the caller disposes.</returns>
    /// <exception cref="InvalidDataException">The file is larger than one array can hold.</exception>
    /// <exception cref="NotSupportedException">The format is not supported.</exception>
    public static async Task<ImageFrame> ReadAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var length = CheckedFileLength(RandomAccess.GetLength(handle));
        var bytes = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var read = 0;
            while (read < length)
            {
                var count = await RandomAccess.ReadAsync(handle, bytes.AsMemory(read, length - read), read, cancellationToken).ConfigureAwait(false);
                if (count == 0)
                {
                    break;
                }

                read += count;
            }

            return ImageFrame.Decode(bytes.AsMemory(0, read), cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }

    /// <summary>Encodes a frame and writes it to a file, in the format its extension names.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="path">The file, which is replaced.</param>
    /// <param name="cancellationToken">Cancels encoding and writing.</param>
    /// <returns>A task that completes when the file is written.</returns>
    /// <exception cref="NotSupportedException">No encoder writes the extension's format.</exception>
    public static Task WriteAsync(ImageFrame frame, string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return ImageEncoders.TryGetFormat(Path.GetExtension(path.AsSpan()), out var format)
            ? WriteAsync(frame, format, path, cancellationToken)
            : throw new NotSupportedException("No encoder writes the file's extension.");
    }

    /// <summary>Encodes a frame in a format and writes it to a file.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="format">The format.</param>
    /// <param name="path">The file, which is replaced.</param>
    /// <param name="cancellationToken">Cancels encoding and writing.</param>
    /// <returns>A task that completes when the file is written.</returns>
    public static async Task WriteAsync(ImageFrame frame, ImageFileFormat format, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var encoded = new FrameBufferWriter(frame.Pixels.Length);
        Encode(frame, format, encoded, cancellationToken);
        using var handle = File.OpenHandle(path, FileMode.Create, FileAccess.Write, FileShare.None, FileOptions.Asynchronous, encoded.WrittenCount);
        await RandomAccess.WriteAsync(handle, encoded.WrittenMemory, 0, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks a file length before narrowing it to the array capacity.</summary>
    /// <param name="length">The nonnegative file length reported by the platform.</param>
    /// <returns>The file length as an array length.</returns>
    /// <exception cref="InvalidDataException">The file is larger than one array can hold.</exception>
    internal static int CheckedFileLength(long length) =>
        length <= Array.MaxLength ? (int)length : throw new InvalidDataException("The image file is larger than one array can hold.");
}
