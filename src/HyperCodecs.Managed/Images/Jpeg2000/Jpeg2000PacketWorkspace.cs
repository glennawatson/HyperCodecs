// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Owns tile packet state and the optional index for lazy code-block decoding.</summary>
internal ref struct Jpeg2000PacketWorkspace
{
    /// <summary>The tag trees and indexed codeword fragments.</summary>
    private Jpeg2000LayerStorage _storage;

    /// <summary>The retained code-block entries in subband order.</summary>
    private Jpeg2000RowBlockIndex _catalog;

    /// <summary>Gets the packet header state and codeword fragments.</summary>
    [UnscopedRef]
    internal ref Jpeg2000LayerStorage Storage => ref _storage;

    /// <summary>Gets the active block references used by row output.</summary>
    [UnscopedRef]
    internal ref Jpeg2000RowBlockIndex Catalog => ref _catalog;

    /// <summary>Returns the packet and code-block index rentals.</summary>
    internal void Dispose()
    {
        _catalog.Dispose();
        _storage.Dispose();
    }
}
