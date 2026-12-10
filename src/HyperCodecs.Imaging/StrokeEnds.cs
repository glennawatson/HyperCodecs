// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>Which ends of a stroked segment continue past their points, for square caps.</summary>
/// <param name="Start">Whether the start does.</param>
/// <param name="End">Whether the end does.</param>
[DebuggerDisplay("StrokeEnds Start {Start}, End {End}")]
internal readonly record struct StrokeEnds(bool Start, bool End);
