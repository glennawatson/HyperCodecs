// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>What the context states of a CABAC slice are initialised from.</summary>
/// <param name="Contexts">The state of each context.</param>
/// <param name="IsIntra">Whether the slice is an I slice.</param>
/// <param name="InitialisationIndicator">The slice's cabac_init_idc.</param>
/// <param name="Quantiser">The quantiser the slice starts from.</param>
internal readonly record struct H264ContextAdaptiveBinaryArithmeticCodingSliceStart(byte[] Contexts, bool IsIntra, int InitialisationIndicator, int Quantiser);
