// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression;

/// <summary>Points to the first decoded occurrence of an LZW string.</summary>
/// <param name="Offset">The starting byte in the output.</param>
/// <param name="Length">The number of bytes in the string.</param>
internal readonly record struct LzwDecodedString(int Offset, int Length);
