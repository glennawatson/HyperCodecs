// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>The encoding and size fields of a Zstandard literals section.</summary>
/// <param name="Mode">The source of the literal bytes and optional prefix tree.</param>
/// <param name="HeaderLength">The number of bytes used by the header fields.</param>
/// <param name="PackedLength">The payload bytes, including the prefix tree when present.</param>
/// <param name="PlainLength">The number of literal bytes to regenerate.</param>
/// <param name="FourStreams">Whether the payload contains a jump table and four literal streams.</param>
internal readonly record struct ZstandardLiteralsLayout(int Mode, int HeaderLength, int PackedLength, int PlainLength, bool FourStreams);
