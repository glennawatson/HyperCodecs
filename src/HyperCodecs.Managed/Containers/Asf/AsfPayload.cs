// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>One payload of a data packet: a part of a media object, with what its header says about the whole object.</summary>
/// <param name="Stream">The stream number, 1 to 127.</param>
/// <param name="IsKey">Whether the object is a key frame.</param>
/// <param name="ObjectNumber">The number of the object among its stream's objects.</param>
/// <param name="Offset">Where the payload's data lies in the object.</param>
/// <param name="ObjectSize">The bytes in the whole object.</param>
/// <param name="TimeMilliseconds">The object's presentation time in milliseconds, preroll included.</param>
/// <param name="FileOffset">The file offset of the payload's data.</param>
/// <param name="Length">The bytes of data in the payload.</param>
/// <param name="PacketOffset">The file offset of the data packet that holds the payload.</param>
internal readonly record struct AsfPayload(int Stream, bool IsKey, uint ObjectNumber, uint Offset, uint ObjectSize, uint TimeMilliseconds, long FileOffset, int Length, long PacketOffset);
