// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>Locates the table header, fixed-size rows and optional heap gap.</summary>
/// <param name="HeaderOffset">The first optional card of the binary table.</param>
/// <param name="DataOffset">The start of the table rows.</param>
/// <param name="RowBytes">The number of bytes in each row.</param>
/// <param name="Rows">The number of table rows.</param>
/// <param name="SupplementalBytes">The size of the heap and any preceding gap.</param>
internal readonly record struct FitsTileTable(int HeaderOffset, int DataOffset, int RowBytes, int Rows, int SupplementalBytes);
