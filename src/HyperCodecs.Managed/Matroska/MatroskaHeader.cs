// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Matroska;

/// <summary>The header of an element in a file: its ID and where it and its content lie.</summary>
/// <param name="Identifier">The ID.</param>
/// <param name="Offset">The file offset of the header.</param>
/// <param name="PayloadStart">The file offset of the first byte of the content.</param>
/// <param name="End">The file offset after the content, or <see cref="Ebml.UnknownSize"/> when the size is not known.</param>
internal readonly record struct MatroskaHeader(uint Identifier, long Offset, long PayloadStart, long End);
