// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Compression;

/// <summary>A growable LZW destination that keeps its earlier output available for dictionary references.</summary>
public interface ILzwDecodeBuffer : IBufferWriter<byte>
{
    /// <summary>Gets the bytes committed by <see cref="IBufferWriter{T}.Advance"/>, without invalidating a pending write span.</summary>
    ReadOnlySpan<byte> WrittenSpan { get; }
}
