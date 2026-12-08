// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Checks that an animation too large for a RIFF form is rejected.</summary>
public sealed class WebpAnimationSizeLimitTests
{
    /// <summary>The factor that makes each written byte advance the position by a gigabyte.</summary>
    private const long Scale = 1L << 30;

    /// <summary>The solid pixel of the single frame.</summary>
    private static readonly byte[] Pixel = [0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>Rejects an animation whose output length passes the RIFF limit.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Encode_OutputPastTheRiffLimit_Throws(CancellationToken token)
    {
        ImageSize size = new(1, 1);
        await Assert.That(() => Encode(size, token)).Throws<InvalidOperationException>();
    }

    /// <summary>Encodes one frame into a stream that reports inflated positions.</summary>
    /// <param name="size">The canvas size.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void Encode(ImageSize size, CancellationToken token)
    {
        var frame = new WebpAnimationFrame(Pixel, size, 0, 0, default, false, false);
        using ScaledPositionStream output = new(Scale);
        WebpAnimationEncoder.Encode([frame], size, 0, 0, output, token);
    }

    /// <summary>A seekable write-only stream whose position grows faster than the bytes written.</summary>
    /// <param name="scale">The position advance per written byte.</param>
    private sealed class ScaledPositionStream(long scale) : Stream
    {
        /// <inheritdoc/>
        public override bool CanRead => false;

        /// <inheritdoc/>
        public override bool CanSeek => true;

        /// <inheritdoc/>
        public override bool CanWrite => true;

        /// <inheritdoc/>
        public override long Length => Position;

        /// <inheritdoc/>
        public override long Position { get; set; }

        /// <inheritdoc/>
        public override void Flush()
        {
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => Position += count * scale;

        /// <inheritdoc/>
        public override void Write(ReadOnlySpan<byte> buffer) => Position += buffer.Length * scale;
    }
}
