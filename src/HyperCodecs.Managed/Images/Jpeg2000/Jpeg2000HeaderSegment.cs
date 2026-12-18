// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The position of one marker segment in a header.</summary>
/// <param name="Marker">The marker code.</param>
/// <param name="LengthAt">The offset of the segment length field.</param>
/// <param name="Length">The payload length after the length field.</param>
internal readonly record struct Jpeg2000HeaderSegment(ushort Marker, int LengthAt, int Length);
