// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A stream that reports a longer length than the bytes it holds, like a file that was cut after it was measured.</summary>
/// <param name="content">The bytes that the stream holds.</param>
/// <param name="claimedLength">The length that the stream reports.</param>
internal sealed class ShortReadStream(byte[] content, long claimedLength) : MemoryStream(content, writable: false)
{
    /// <inheritdoc />
    public override long Length => claimedLength;
}
