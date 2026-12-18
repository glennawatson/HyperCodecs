// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The reusable main and tile marker tables for codestreams with more than 32 components.</summary>
internal readonly record struct Jpeg2000ComponentTables : IDisposable
{
    /// <summary>Each scope stores coding, quantization and region markers separately.</summary>
    private const int TablesPerScope = 3;

    /// <summary>The main and tile tables are rented as one buffer.</summary>
    private readonly int[]? _storage;

    /// <summary>The number of components indexed by each table.</summary>
    private readonly int _components;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000ComponentTables"/> struct.</summary>
    /// <param name="components">The validated component count from SIZ.</param>
    internal Jpeg2000ComponentTables(int components)
    {
        _components = components;
        if (components > Jpeg2000Header.MaximumNativeComponents)
        {
            _storage = ArrayPool<int>.Shared.Rent((TablesPerScope + TablesPerScope) * components);
        }
    }

    /// <summary>Gets whether the component marker tables use rented storage.</summary>
    internal bool HasExtended => _storage is not null;

    /// <summary>Returns any extended marker table storage to the pool.</summary>
    public void Dispose()
    {
        if (_storage is not null)
        {
            ArrayPool<int>.Shared.Return(_storage);
        }
    }

    /// <summary>Gets the wire width of Ccoc, Cqcc and Crgn in T.800 Annex A.</summary>
    /// <param name="components">The number of components from SIZ.</param>
    /// <returns>The number of bytes in a component index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int IndexBytes(int components) => components <= byte.MaxValue + 1 ? 1 : sizeof(ushort);

    /// <summary>Reads a component index, already bounded by the marker's payload length.</summary>
    /// <param name="payload">The bounded marker payload starting at the index.</param>
    /// <param name="width">The index width selected by SIZ.</param>
    /// <returns>The encoded component index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ReadIndex(ReadOnlySpan<byte> payload, int width) => width == 1 ? payload[0] : BinaryPrimitives.ReadUInt16BigEndian(payload);

    /// <summary>Clears and returns one marker table for the requested scope.</summary>
    /// <param name="kind">The index of the marker kind in either scope.</param>
    /// <param name="tile">Whether the table belongs to the current tile header.</param>
    /// <returns>The reusable marker table or empty for a compact codestream.</returns>
    internal Memory<int> Reset(int kind, bool tile)
    {
        if (_storage is null)
        {
            return default;
        }

        var position = ((tile ? TablesPerScope : 0) + kind) * _components;
        var table = _storage.AsMemory(position, _components);
        table.Span.Clear();
        return table;
    }
}
