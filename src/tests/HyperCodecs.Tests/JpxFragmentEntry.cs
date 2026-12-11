// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Writes entries for JPX fixtures that refer to local data.</summary>
internal static class JpxFragmentEntry
{
    /// <summary>Fills the range fields and leaves the zero data reference index in place.</summary>
    /// <param name="entry">The zeroed entry storage.</param>
    /// <param name="offset">The absolute file offset.</param>
    /// <param name="length">The fragment's byte length.</param>
    internal static void WriteLocal(Span<byte> entry, int offset, int length)
    {
        BinaryPrimitives.WriteUInt64BigEndian(entry, (ulong)offset);
        BinaryPrimitives.WriteUInt32BigEndian(entry[sizeof(ulong)..], (uint)length);
    }
}
