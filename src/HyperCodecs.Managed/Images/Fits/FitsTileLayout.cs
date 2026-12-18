// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The ranges and row geometry needed to read one tiled image plane.</summary>
/// <param name="Table">The table's physical framing.</param>
/// <param name="HeapOffset">The absolute start of the heap.</param>
/// <param name="HeapLength">The heap byte length.</param>
/// <param name="Compression">The compression used for primary tile descriptors.</param>
/// <param name="RiceBlockSize">The number of samples per Rice block, or zero for gzip.</param>
/// <param name="Columns">The variable arrays carrying each tile's pixels.</param>
/// <param name="Grid">The selected plane's tile geometry.</param>
/// <param name="Quantization">The optional floating-point quantization method.</param>
internal readonly record struct FitsTileLayout(
    FitsTileTable Table,
    int HeapOffset,
    int HeapLength,
    FitsTileCompression Compression,
    int RiceBlockSize,
    FitsTileColumns Columns,
    FitsTileGrid Grid,
    FitsTileQuantization Quantization);
