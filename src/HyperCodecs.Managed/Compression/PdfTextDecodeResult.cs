// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Compression;

/// <summary>The outcome of decoding PDF ASCII85 or ASCIIHex text.</summary>
/// <param name="Written">The bytes written to the destination.</param>
/// <param name="Conforming">
/// Whether the text followed every rule of its filter. Text that breaks a rule still decodes as far as it can, as PDF readers
/// show damaged streams rather than drop them.
/// </param>
[DebuggerDisplay("PdfTextDecodeResult Written = {Written}, Conforming = {Conforming}")]
public readonly record struct PdfTextDecodeResult(int Written, bool Conforming);
