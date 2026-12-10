// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>The nearest palette colour found so far.</summary>
/// <param name="Distance">Its squared distance.</param>
/// <param name="Index">Its position in the sorted palette.</param>
internal readonly record struct PaletteBest(int Distance, int Index);
