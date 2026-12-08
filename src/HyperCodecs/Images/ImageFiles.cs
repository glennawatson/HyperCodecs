// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images;

/// <summary>Loads and saves standalone image files.</summary>
public static class ImageFiles
{
    /// <summary>Loads a raster by signature, with an extension hint for formats without a reliable signature.</summary>
    /// <param name="path">The encoded raster's path.</param>
    /// <param name="cancellationToken">Cancels reading and decoding.</param>
    /// <returns>The decoded RGBA8 raster.</returns>
    public static async ValueTask<RedGreenBlueAlphaImage> LoadAsync(string path, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var extension = Path.GetExtension(path.AsSpan());
        if (extension.Equals(".jbg", StringComparison.OrdinalIgnoreCase) || extension.Equals(".jbig", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".bie", StringComparison.OrdinalIgnoreCase))
        {
            var size = JbigImages.GetSize(bytes, cancellationToken);
            var pixels = GC.AllocateUninitializedArray<byte>(size.RedGreenBlueAlphaByteCount);
            _ = JbigImages.Decode(bytes, pixels, cancellationToken);
            return new(size, pixels);
        }

        return ImageDecoders.Load(bytes, cancellationToken);
    }

    /// <summary>Loads a composited display frame from a GIF or PNG file.</summary>
    /// <param name="path">The encoded image's path.</param>
    /// <param name="frameIndex">The zero-based display frame index.</param>
    /// <param name="cancellationToken">Cancels reading and decoding.</param>
    /// <returns>The entire RGBA8 display canvas before disposal of the selected frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame index is out of range.</exception>
    /// <exception cref="NotSupportedException">The file is neither GIF nor PNG.</exception>
    public static async ValueTask<RedGreenBlueAlphaImage> LoadFrameAsync(string path, int frameIndex, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        return ImageFrames.Load(bytes, frameIndex, cancellationToken);
    }

    /// <summary>Loads an SVG or SVGZ file and renders it at the given viewport size.</summary>
    /// <param name="path">The SVG document's path.</param>
    /// <param name="viewport">The rendered dimensions.</param>
    /// <param name="cancellationToken">Cancels reading and rendering.</param>
    /// <returns>The rendered RGBA8 raster.</returns>
    public static async ValueTask<RedGreenBlueAlphaImage> LoadSvgAsync(string path, ImageSize viewport, CancellationToken cancellationToken)
    {
        var length = viewport.RedGreenBlueAlphaByteCount;
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var pixels = GC.AllocateUninitializedArray<byte>(length);
        SvgRenderer.Render(bytes, viewport, pixels, cancellationToken);
        return new(viewport, pixels);
    }

    /// <summary>Encodes an image using the path extension and replaces the output only after the file is complete.</summary>
    /// <param name="path">The destination path, including a supported file extension.</param>
    /// <param name="image">The image to write.</param>
    /// <param name="cancellationToken">Cancels encoding and file writes.</param>
    /// <returns>A task that completes when the file has been replaced.</returns>
    /// <exception cref="ArgumentNullException">The image is null.</exception>
    /// <exception cref="NotSupportedException">No encoder supports the destination extension.</exception>
    public static async ValueTask SaveAsync(string path, RedGreenBlueAlphaImage image, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(image);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ImageEncoders.TryGetFormat(Path.GetExtension(path.AsSpan()), out var format))
        {
            throw new NotSupportedException("No image encoder supports the destination extension.");
        }

        var destination = Path.GetFullPath(path);
        var temporary = Path.Join(Path.GetDirectoryName(destination.AsSpan()), Path.GetRandomFileName());
        var output = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(format, image.Pixels.Span, image.Size, output, cancellationToken);
        var created = false;
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1, useAsync: true))
            {
                created = true;
                await file.WriteAsync(output.WrittenMemory, cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (created)
            {
                File.Delete(temporary);
            }
        }
    }
}
