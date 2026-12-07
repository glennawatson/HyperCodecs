// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A single-cleanup-pass codestream with independently editable headers.</summary>
/// <param name="Data">The rewritten codestream.</param>
/// <param name="Style">The byte position of the code-block style.</param>
/// <param name="Packet">The byte position of the only packet.</param>
internal readonly record struct Jpeg2000LayerInputInitialPass(byte[] Data, int Style, int Packet);
