// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One entry of a test AVI original index.</summary>
/// <param name="Identifier">The chunk code, such as "00dc".</param>
/// <param name="Flags">The flags, such as 0x10 for a key frame.</param>
/// <param name="Size">The chunk size.</param>
internal sealed record AviTestIndexEntry(string Identifier, uint Flags, uint Size);
