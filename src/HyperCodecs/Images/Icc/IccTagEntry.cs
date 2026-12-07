// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Identifies a tag element relative to the start of an ICC profile.</summary>
/// <param name="Signature">The tag directory signature.</param>
/// <param name="Offset">The byte offset of its element.</param>
/// <param name="Length">The unpadded element length.</param>
internal readonly record struct IccTagEntry(uint Signature, uint Offset, uint Length);
