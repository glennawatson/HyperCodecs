// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Exposes packed bytes through a stream that cannot report or change its position.</summary>
/// <param name="pixels">The packed test samples.</param>
internal sealed class BigTiffEncoderTestsSequentialPixelStream(byte[] pixels) : MemoryStream(pixels, writable: false)
{
    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
}
