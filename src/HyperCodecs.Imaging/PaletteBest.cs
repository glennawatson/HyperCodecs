// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The nearest palette colour found so far.</summary>
/// <param name="Distance">Its squared distance.</param>
/// <param name="Index">Its position in the sorted palette.</param>
[DebuggerDisplay("PaletteBest Distance {Distance}, Index {Index}")]
internal readonly record struct PaletteBest(int Distance, int Index);
