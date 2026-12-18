// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Matroska;

/// <summary>One EBML element held in memory: its ID and where its content lies.</summary>
/// <param name="Identifier">The ID.</param>
/// <param name="Start">The index of the first byte of the content.</param>
/// <param name="End">The index after the last byte of the content.</param>
internal readonly record struct EbmlElement(uint Identifier, int Start, int End);
