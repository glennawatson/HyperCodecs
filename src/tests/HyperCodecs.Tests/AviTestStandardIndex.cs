// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The header fields of a test OpenDML standard index.</summary>
/// <param name="Identifier">The chunk code, such as "ix00".</param>
/// <param name="ChunkIdentifier">The code of the chunks indexed, such as "00dc".</param>
/// <param name="EntryWords">The 32-bit words in each entry.</param>
/// <param name="IndexType">The index type; 1 for an index of chunks.</param>
/// <param name="EntriesInUse">The entries the header claims.</param>
internal sealed record AviTestStandardIndex(string Identifier, string ChunkIdentifier, ushort EntryWords, byte IndexType, uint EntriesInUse);
