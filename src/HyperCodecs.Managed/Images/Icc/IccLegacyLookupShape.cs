// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Describes the channel layout of an ICC.1 legacy lookup.</summary>
/// <param name="InputEntries">The number of entries for each input tone table.</param>
/// <param name="OutputEntries">The number of entries for each output tone table.</param>
/// <param name="Channels">The input channel count.</param>
/// <param name="Bytes">The byte width of an entry.</param>
/// <param name="XyzInput">Whether to apply the matrix before the curves.</param>
internal readonly record struct IccLegacyLookupShape(int InputEntries, int OutputEntries, int Channels, int Bytes, bool XyzInput);
