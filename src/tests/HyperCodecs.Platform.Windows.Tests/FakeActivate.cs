// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Tests;

/// <summary>An <c>IMFActivate</c> made in test code that makes the transform the test chose, or fails with the HRESULT the test chose.</summary>
internal sealed unsafe class FakeActivate : IDisposable
{
    /// <summary>The methods of <c>IMFActivate</c> up to <c>ActivateObject</c>.</summary>
    private const int SlotCount = 34;

    /// <summary>The <c>IMFActivate::ActivateObject</c> slot.</summary>
    private const int ActivateObjectSlot = 33;

    /// <summary>The COM object the code under test is given.</summary>
    private readonly FakeCom _com;

    /// <summary>The transform that is made when the activation succeeds.</summary>
    private readonly FakeMediaTransform? _transform;

    /// <summary>Initializes a new instance of the <see cref="FakeActivate"/> class.</summary>
    /// <param name="result">The HRESULT the activation gives.</param>
    /// <param name="transform">The transform to hand over when the result is a success, or <see langword="null"/>.</param>
    internal FakeActivate(int result, FakeMediaTransform? transform)
    {
        Result = result;
        _transform = transform;
        _com = new(SlotCount);
        _com.SetSlot(ActivateObjectSlot, (delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)&ActivateObjectThunk);
    }

    /// <summary>Gets the pointer a COM caller is given.</summary>
    internal void* Pointer => _com.PointerFor(this);

    /// <summary>Gets the HRESULT the activation gives.</summary>
    internal int Result { get; }

    /// <summary>Frees the object's memory.</summary>
    public void Dispose() => _com.Dispose();

    /// <summary>Makes the transform, or fails.</summary>
    /// <param name="self">The object.</param>
    /// <param name="identifier">The interface asked for, which is ignored.</param>
    /// <param name="instance">Receives the transform.</param>
    /// <returns>The HRESULT the test chose.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int ActivateObjectThunk(void* self, Guid* identifier, void** instance)
    {
        _ = identifier;
        var activate = FakeCom.Owner<FakeActivate>(self);
        *instance = activate._transform is null ? null : activate._transform.Pointer;
        return activate.Result;
    }
}
#endif
