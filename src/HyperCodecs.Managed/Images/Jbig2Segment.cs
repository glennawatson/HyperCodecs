// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Locates a JBIG2 segment in its containing byte span.</summary>
/// <param name="Number">The segment number used by subsequent references.</param>
/// <param name="Type">The six-bit segment type from the JBIG2 standard.</param>
/// <param name="Page">The one-based page association, or zero for a global segment.</param>
/// <param name="DataOffset">The byte offset of the payload relative to the start of the containing span.</param>
/// <param name="DataLength">The resolved length of the payload in bytes.</param>
/// <param name="HasStreamingLength">True if the encoder supplied a termination marker instead of the payload length.</param>
/// <param name="ReferenceOffset">The byte offset of the referred-to segment number list.</param>
/// <param name="ReferenceCount">The number of referred-to segment numbers.</param>
[DebuggerDisplay("Segment {Number}, type {Type}, page {Page}, {DataLength} bytes")]
public readonly record struct Jbig2Segment(
    uint Number,
    byte Type,
    uint Page,
    int DataOffset,
    int DataLength,
    bool HasStreamingLength,
    int ReferenceOffset,
    int ReferenceCount);
