// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Webp;

/// <summary>Provides WebP bit writers with either a caller-owned output window or a reusable stream window.</summary>
internal readonly ref struct WebpEncodeOutput
{
    /// <summary>The still image's output buffer writer.</summary>
    private readonly IBufferWriter<byte>? _writer;

    /// <summary>The animation's seekable stream.</summary>
    private readonly Stream? _stream;

    /// <summary>The reusable stream window.</summary>
    private readonly Span<byte> _scratch;

    /// <summary>Initializes a new instance of the <see cref="WebpEncodeOutput"/> struct backed by a buffer writer.</summary>
    /// <param name="writer">The output writer.</param>
    internal WebpEncodeOutput(IBufferWriter<byte> writer) => _writer = writer;

    /// <summary>Initializes a new instance of the <see cref="WebpEncodeOutput"/> struct backed by a stream.</summary>
    /// <param name="stream">The open output stream.</param>
    /// <param name="scratch">The reusable bounded stream buffer.</param>
    internal WebpEncodeOutput(Stream stream, Span<byte> scratch)
    {
        _stream = stream;
        _scratch = scratch;
    }

    /// <summary>Gets whether to measure the bits instead of writing them.</summary>
    internal bool IsMeasuring => _writer is null && _stream is null;

    /// <summary>Gets a writable window.</summary>
    /// <param name="minimum">The requested minimum number of bytes.</param>
    /// <returns>The current window.</returns>
    internal Span<byte> GetSpan(int minimum) => _writer is null ? _scratch : _writer.GetSpan(minimum);

    /// <summary>Commits bytes written into the current window.</summary>
    /// <param name="count">The written prefix length.</param>
    internal void Advance(int count)
    {
        if (_writer is null)
        {
            _stream?.Write(_scratch[..count]);
        }
        else
        {
            _writer.Advance(count);
        }
    }
}
