// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A run of columns, from the first to just before the end.</summary>
/// <param name="Left">The first column.</param>
/// <param name="Right">The column just past the last.</param>
[DebuggerDisplay("ColumnRange Left {Left}, Right {Right}")]
internal readonly record struct ColumnRange(int Left, int Right);
