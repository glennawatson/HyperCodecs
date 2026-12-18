// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Wmf;

/// <summary>Manages the least-free-slot allocation rule of the WMF object table.</summary>
internal ref struct WmfObjects
{
    /// <summary>The caller-provided object slots.</summary>
    private readonly Span<WmfObject> _slots;

    /// <summary>The lowest possible available slot.</summary>
    private int _next;

    /// <summary>Initializes a new instance of the <see cref="WmfObjects"/> struct.</summary>
    /// <param name="slots">The allocated object table.</param>
    internal WmfObjects(Span<WmfObject> slots)
    {
        slots.Clear();
        _slots = slots;
    }

    /// <summary>Stores an object in the lowest available slot.</summary>
    /// <param name="value">The pen or brush.</param>
    /// <param name="canvas">The drawing work budget.</param>
    /// <exception cref="InvalidDataException">No slot remains in the declared object table.</exception>
    internal void Add(WmfObject value, scoped ref WmfCanvas canvas)
    {
        while (_next < _slots.Length && _slots[_next].Kind != WmfObjectKind.Empty)
        {
            canvas.Spend(1);
            _next++;
        }

        if (_next == _slots.Length)
        {
            throw new InvalidDataException("The WMF exceeds its declared graphics object table.");
        }

        _slots[_next] = value;
        _next++;
    }

    /// <summary>Selects a dynamically created or stock object into the current context.</summary>
    /// <param name="handle">The object index or flagged stock handle.</param>
    /// <param name="context">The current drawing state.</param>
    /// <returns>The state with its pen or brush replaced.</returns>
    internal readonly WmfContext Select(ushort handle, in WmfContext context)
    {
        var value = (handle & WmfObject.StockFlag) == 0 ? Get(handle) : WmfObject.GetStock(handle);
        return value.Kind == WmfObjectKind.Pen ? context with { Pen = value.Color } : context with { Brush = value.Color };
    }

    /// <summary>Frees a dynamically created object slot.</summary>
    /// <param name="handle">The object index.</param>
    internal void Delete(ushort handle)
    {
        _ = Get(handle);
        _slots[handle] = default;
        _next = Math.Min(_next, handle);
    }

    /// <summary>Validates an object-table index and reads its object.</summary>
    /// <param name="handle">An unflagged object index.</param>
    /// <returns>The pen or brush at that index.</returns>
    /// <exception cref="InvalidDataException">The index is out of bounds or not in use.</exception>
    private readonly WmfObject Get(ushort handle) => handle < _slots.Length && _slots[handle].Kind != WmfObjectKind.Empty
        ? _slots[handle]
        : throw new InvalidDataException("The WMF references an undefined graphics object.");
}
