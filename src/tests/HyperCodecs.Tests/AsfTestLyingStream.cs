// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A stream that says it is longer than the bytes it holds, as a file that shrinks while it is read does.</summary>
internal sealed class AsfTestLyingStream : MemoryStream
{
    /// <summary>The length the stream claims.</summary>
    private readonly long _claimedLength;

    /// <summary>Initializes a new instance of the <see cref="AsfTestLyingStream"/> class.</summary>
    /// <param name="bytes">The bytes the stream holds.</param>
    /// <param name="claimedLength">The length the stream claims.</param>
    internal AsfTestLyingStream(byte[] bytes, long claimedLength)
        : base(bytes) => _claimedLength = claimedLength;

    /// <inheritdoc/>
    public override long Length => _claimedLength;
}
