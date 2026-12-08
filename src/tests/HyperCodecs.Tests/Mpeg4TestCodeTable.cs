// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The lengths and code words of a variable-length code, ending with its escape code.</summary>
/// <param name="Lengths">The code lengths.</param>
/// <param name="Codes">The code words.</param>
internal sealed record Mpeg4TestCodeTable(byte[] Lengths, uint[] Codes);
