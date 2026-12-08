// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using Ole32 = HyperCodecs.Platform.Audio.Windows.NativeMethods;

namespace HyperCodecs.Platform.Imaging.Windows;

/// <summary>Provides thread-scoped activation for Windows Imaging Component COM objects.</summary>
internal static unsafe class WicCom
{
    /// <summary>Requests loading the class in the current process.</summary>
    private const uint InProcessServer = 1;

    /// <summary>Requests COM's multithreaded apartment when the caller has none.</summary>
    private const uint MultiThreaded = 0;

    /// <summary>
    /// Starts COM on the calling thread in the multithreaded apartment, unless the thread already has another apartment, which then
    /// carries on. When COM cannot start, the calls that make objects fail and give the reason.
    /// </summary>
    /// <returns>Whether this call needs a matching <see cref="Leave"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Enter() => Ole32.ComInitializeExtended(0, MultiThreaded) >= 0;

    /// <summary>Balances a successful initialization on the current thread.</summary>
    /// <param name="uninitialize">Whether the matching apartment entry increased COM's initialization count.</param>
    internal static void Leave(bool uninitialize)
    {
        if (uninitialize)
        {
            Ole32.ComUninitialize();
        }
    }

    /// <summary>Activates one known in-process system class instead of using registry codec discovery.</summary>
    /// <param name="classIdentifier">The exact Microsoft class identifier.</param>
    /// <param name="interfaceIdentifier">The interface required from that class.</param>
    /// <param name="instance">Receives the acquired COM reference on success.</param>
    /// <returns>The COM status.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Create(Guid classIdentifier, Guid interfaceIdentifier, void** instance) =>
        Ole32.ComCreateInstance(&classIdentifier, null, InProcessServer, &interfaceIdentifier, instance);

    /// <summary>Activates a class, and throws when Windows cannot.</summary>
    /// <param name="classIdentifier">The exact Microsoft class identifier.</param>
    /// <param name="interfaceIdentifier">The interface required from that class.</param>
    /// <param name="instance">Receives the acquired COM reference.</param>
    /// <param name="operation">What the backend attempted, for the failure reason.</param>
    /// <exception cref="IOException">Windows could not make the object.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Create(Guid classIdentifier, Guid interfaceIdentifier, void** instance, string operation) =>
        Check(Create(classIdentifier, interfaceIdentifier, instance), operation);

    /// <summary>Throws when a native call failed.</summary>
    /// <param name="status">The HRESULT the call gave.</param>
    /// <param name="operation">What the backend attempted, for the failure reason.</param>
    /// <exception cref="IOException">The status is a failure.</exception>
    internal static void Check(int status, string operation)
    {
        if (status < 0)
        {
            throw new IOException(Describe(operation, status)) { HResult = status };
        }
    }

    /// <summary>Describes a failed native operation including its exact HRESULT.</summary>
    /// <param name="operation">What the backend attempted.</param>
    /// <param name="status">The failure reported by Windows.</param>
    /// <returns>A reason suitable for falling back to managed codecs.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string Describe(string operation, int status) =>
        string.Create(CultureInfo.InvariantCulture, $"Windows Imaging Component failed while {operation} (0x{status:X8}).");
}
