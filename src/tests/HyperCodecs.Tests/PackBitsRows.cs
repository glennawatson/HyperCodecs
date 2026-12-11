// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Tests;

/// <summary>Generated rows for the PackBits round trip.</summary>
/// <param name="Data">The rows, one after another.</param>
/// <param name="RowBytes">The bytes in one row.</param>
[DebuggerDisplay("PackBitsRows {Data.Length} bytes in rows of {RowBytes}")]
public sealed record PackBitsRows(byte[] Data, int RowBytes);
