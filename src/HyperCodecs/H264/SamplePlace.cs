// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>The column and row of a sample inside a block.</summary>
/// <param name="Column">The column.</param>
/// <param name="Row">The row.</param>
[DebuggerDisplay("SamplePlace: column {Column}, row {Row}")]
internal readonly record struct SamplePlace(int Column, int Row);
