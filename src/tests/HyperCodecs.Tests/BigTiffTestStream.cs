// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A memory stream that reports the capabilities that a test chooses, so that argument checks can be reached.</summary>
/// <param name="canRead">Whether the stream reports that it can be read.</param>
/// <param name="canWrite">Whether the stream reports that it can be written.</param>
/// <param name="canSeek">Whether the stream reports that it can seek.</param>
internal sealed class BigTiffTestStream(bool canRead, bool canWrite, bool canSeek) : MemoryStream
{
    /// <inheritdoc />
    public override bool CanRead => canRead;

    /// <inheritdoc />
    public override bool CanWrite => canWrite;

    /// <inheritdoc />
    public override bool CanSeek => canSeek;
}
