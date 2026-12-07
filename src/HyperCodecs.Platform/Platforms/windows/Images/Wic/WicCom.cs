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
    /// <summary>Fallback reason when the system COM entry points do not exist.</summary>
    internal const string Unavailable = "Windows Imaging Component is unavailable on this system.";

    /// <summary>COM initialization failed because this thread has a different apartment model.</summary>
    private const int ChangedMode = unchecked((int)0x80010106);

    /// <summary>Requests loading the class in the current process.</summary>
    private const uint InProcessServer = 1;

    /// <summary>Requests COM's multithreaded apartment when the caller has none.</summary>
    private const uint MultiThreaded = 0;

    /// <summary>Initializes COM if possible, or uses the caller's existing apartment.</summary>
    /// <param name="uninitialize">Whether this call needs a matching uninitialization.</param>
    /// <param name="reason">The platform or initialization error, if any.</param>
    /// <returns>Whether COM calls are available on the calling thread.</returns>
    internal static bool TryEnter(out bool uninitialize, out string? reason)
    {
        uninitialize = false;
        reason = Unavailable;
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        int status;
        try
        {
            status = Ole32.CoInitializeEx(0, MultiThreaded);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }

        if (status < 0 && status != ChangedMode)
        {
            reason = Describe("initializing COM", status);
            return false;
        }

        uninitialize = status >= 0;
        reason = null;
        return true;
    }

    /// <summary>Balances a successful initialization on the current thread.</summary>
    /// <param name="uninitialize">Whether the matching apartment entry increased COM's initialization count.</param>
    internal static void Leave(bool uninitialize)
    {
        if (uninitialize)
        {
            Ole32.CoUninitialize();
        }
    }

    /// <summary>Activates one known in-process system class instead of using registry codec discovery.</summary>
    /// <param name="classId">The exact Microsoft class identifier.</param>
    /// <param name="interfaceId">The interface required from that class.</param>
    /// <param name="instance">Receives the acquired COM reference on success.</param>
    /// <returns>The COM status.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Create(Guid classId, Guid interfaceId, void** instance) =>
        Ole32.CoCreateInstance(&classId, null, InProcessServer, &interfaceId, instance);

    /// <summary>Describes a failed native operation including its exact HRESULT.</summary>
    /// <param name="operation">What the backend attempted.</param>
    /// <param name="status">The failure reported by Windows.</param>
    /// <returns>A reason suitable for falling back to managed codecs.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string Describe(string operation, int status) =>
        string.Create(CultureInfo.InvariantCulture, $"Windows Imaging Component failed while {operation} (0x{status:X8}).");
}
