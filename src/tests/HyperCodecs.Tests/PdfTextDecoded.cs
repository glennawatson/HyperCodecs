// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Tests;

/// <summary>Decoded filter output as hexadecimal, for comparing in tests.</summary>
/// <param name="Hex">The decoded bytes in hexadecimal.</param>
/// <param name="Conforming">Whether the text followed the filter's rules.</param>
[DebuggerDisplay("PdfTextDecoded {Hex}, Conforming = {Conforming}")]
public sealed record PdfTextDecoded(string Hex, bool Conforming);
