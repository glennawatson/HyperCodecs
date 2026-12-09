// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.Avi;

/// <summary>One RIFF chunk of an AVI file.</summary>
/// <param name="Identifier">The chunk's code.</param>
/// <param name="Length">The bytes of data the header claims.</param>
/// <param name="Data">The file offset of the chunk's data.</param>
internal readonly record struct AviChunk(uint Identifier, uint Length, long Data)
{
    /// <summary>Gets the offset of the next chunk, past the data and its padding byte.</summary>
    internal long Next => Data + Length + (Length & 1);

    /// <summary>Reads a chunk header.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The offset of the header.</param>
    /// <param name="end">The offset the header must end by, no further than the end of the file.</param>
    /// <returns>The chunk, or <see langword="null"/> when no whole header lies before <paramref name="end"/>.</returns>
    internal static AviChunk? Read(FileWindow window, long offset, long end)
    {
        if (offset + AviChunkIdentifiers.ChunkHeaderLength > end)
        {
            return null;
        }

        var header = window.Get(offset, AviChunkIdentifiers.ChunkHeaderLength);
        return new(BinaryPrimitives.ReadUInt32LittleEndian(header), BinaryPrimitives.ReadUInt32LittleEndian(header[sizeof(uint)..]), offset + AviChunkIdentifiers.ChunkHeaderLength);
    }

    /// <summary>Reads the type of a list chunk or the form of a RIFF segment.</summary>
    /// <param name="window">The file.</param>
    /// <returns>The type, or 0 when the chunk is neither or is too short to have a type.</returns>
    /// <remarks>A RIFF segment whose length is zero, as a writer that stopped early leaves it, still has its form.</remarks>
    internal uint ListType(FileWindow window)
    {
        if (Identifier is not (AviChunkIdentifiers.List or AviChunkIdentifiers.Riff) || (Identifier == AviChunkIdentifiers.List && Length < sizeof(uint)))
        {
            return 0;
        }

        var type = window.Get(Data, sizeof(uint));
        return type.Length < sizeof(uint) ? 0 : BinaryPrimitives.ReadUInt32LittleEndian(type);
    }
}
