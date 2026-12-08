// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>How the blocks of an index object are laid out and which column of them is read.</summary>
/// <param name="DataStart">The file offset of the first data packet, which the offsets count from.</param>
/// <param name="SpecifierCount">The index specifiers, which is the number of columns in every block entry.</param>
/// <param name="Column">The column of the specifier that covers the seek stream.</param>
internal readonly record struct AsfIndexLayout(long DataStart, int SpecifierCount, int Column);
