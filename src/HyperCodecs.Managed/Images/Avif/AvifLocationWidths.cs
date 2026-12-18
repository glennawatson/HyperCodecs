// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>The storage widths, in bytes, declared by an AVIF item location table.</summary>
/// <param name="Offset">The per-extent offset field width.</param>
/// <param name="Length">The per-extent length field width.</param>
/// <param name="BaseOffset">The per-item common offset field width.</param>
/// <param name="Index">The per-extent item reference index field width.</param>
internal readonly record struct AvifLocationWidths(int Offset, int Length, int BaseOffset, int Index);
