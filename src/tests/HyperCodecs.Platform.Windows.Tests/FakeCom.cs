// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Tests;

/// <summary>
/// The memory of a COM object made in test code: a pointer to a table of function pointers, then a handle to the managed object that
/// answers for it. Code that calls COM objects through their function tables is given <see cref="PointerFor"/>.
/// </summary>
internal sealed unsafe class FakeCom : IDisposable
{
    /// <summary>The words in the object's memory: the table and the handle.</summary>
    private const int HeaderWords = 2;

    /// <summary>The <c>IUnknown::QueryInterface</c> slot.</summary>
    private const int QueryInterfaceSlot = 0;

    /// <summary>The <c>IUnknown::AddRef</c> slot.</summary>
    private const int AddReferenceSlot = 1;

    /// <summary>The <c>IUnknown::Release</c> slot.</summary>
    private const int ReleaseSlot = 2;

    /// <summary>The pointer to the table of function pointers.</summary>
    private readonly nint _table;

    /// <summary>The memory the COM caller is given a pointer to.</summary>
    private readonly nint _memory;

    /// <summary>The handle that lets the functions find the managed object again.</summary>
    private GCHandle _handle;

    /// <summary>Set to 1 once the memory has been freed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="FakeCom"/> class.</summary>
    /// <param name="slotCount">The number of methods of the interface, with the three of <c>IUnknown</c>.</param>
    internal FakeCom(int slotCount)
    {
        _table = (nint)NativeMemory.AllocZeroed((nuint)(slotCount * sizeof(nint)));
        _memory = (nint)NativeMemory.Alloc((nuint)(HeaderWords * sizeof(nint)));
        ((nint*)_memory)[0] = _table;
        SetSlot(QueryInterfaceSlot, (delegate* unmanaged[Stdcall]<void*, void*, void**, int>)&QueryInterfaceThunk);
        SetSlot(AddReferenceSlot, (delegate* unmanaged[Stdcall]<void*, uint>)&ReferenceThunk);
        SetSlot(ReleaseSlot, (delegate* unmanaged[Stdcall]<void*, uint>)&ReferenceThunk);
    }

    /// <summary>Frees the object's memory.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // The memory stays for the life of the process: a handle that a test did not dispose is released by its finalizer later, and that call must find a live object.
    }

    /// <summary>Finds the managed object that answers for a COM object.</summary>
    /// <typeparam name="T">The type of the managed object.</typeparam>
    /// <param name="self">The pointer the COM caller used.</param>
    /// <returns>The managed object.</returns>
    internal static T Owner<T>(void* self)
        where T : class => (T)RequiredState.Value(GCHandle.FromIntPtr(((nint*)self)[1]).Target);

    /// <summary>Gets the pointer a COM caller is given, once the managed object that answers for the COM object is known.</summary>
    /// <param name="owner">The managed object that answers for the COM object.</param>
    /// <returns>The pointer.</returns>
    internal void* PointerFor(object owner)
    {
        if (!_handle.IsAllocated)
        {
            _handle = GCHandle.Alloc(owner);
            ((nint*)_memory)[1] = GCHandle.ToIntPtr(_handle);
        }

        return (void*)_memory;
    }

    /// <summary>Puts a function in a slot of the table.</summary>
    /// <param name="slot">The place of the method in its interface.</param>
    /// <param name="function">The function, which must use the stdcall convention.</param>
    internal void SetSlot(int slot, void* function) => ((nint*)_table)[slot] = (nint)function;

    /// <summary>Refuses every interface the caller asks for.</summary>
    /// <param name="self">The object.</param>
    /// <param name="identifier">The interface, which is ignored.</param>
    /// <param name="instance">Receives nothing.</param>
    /// <returns><c>E_NOINTERFACE</c>.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int QueryInterfaceThunk(void* self, void* identifier, void** instance)
    {
        _ = self;
        _ = identifier;
        *instance = null;
        return unchecked((int)0x80004002);
    }

    /// <summary>Counts a reference, without keeping count.</summary>
    /// <param name="self">The object.</param>
    /// <returns>A count that is never zero, so the caller does not free anything.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint ReferenceThunk(void* self)
    {
        _ = self;
        return 1;
    }
}
#endif
