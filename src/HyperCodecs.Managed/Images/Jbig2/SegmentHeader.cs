// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The segment fields needed to locate and process its payload.</summary>
/// <param name="Number">The identifier in the stream.</param>
/// <param name="Type">The T.88 segment type.</param>
/// <param name="Page">The page association.</param>
/// <param name="DataLength">The declared payload length.</param>
/// <param name="ReferenceOffset">The offset of the referred-to segment number list.</param>
/// <param name="ReferenceCount">The count of referred-to segments.</param>
internal readonly record struct SegmentHeader(uint Number, byte Type, uint Page, uint DataLength, int ReferenceOffset, int ReferenceCount);
