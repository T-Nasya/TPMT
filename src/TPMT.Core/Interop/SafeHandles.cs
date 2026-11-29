using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TPMT.Core.Interop;

public sealed class SafeTokenHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SafeTokenHandle() : base(true) { }

    public SafeTokenHandle(IntPtr preexistingHandle, bool ownsHandle = true) : base(ownsHandle)
    {
        SetHandle(preexistingHandle);
    }

    protected override bool ReleaseHandle() => Native.CloseHandle(handle);
}

public sealed class SafeProcessHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SafeProcessHandle() : base(true) { }

    public SafeProcessHandle(IntPtr preexistingHandle, bool ownsHandle = true) : base(ownsHandle)
    {
        SetHandle(preexistingHandle);
    }

    protected override bool ReleaseHandle() => Native.CloseHandle(handle);
}

public sealed class SafeSnapshotHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SafeSnapshotHandle() : base(true) { }

    protected override bool ReleaseHandle() => Native.CloseHandle(handle);
}

public sealed class SafeScHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public SafeScHandle() : base(true) { }

    public SafeScHandle(IntPtr preexistingHandle, bool ownsHandle = true) : base(ownsHandle)
    {
        SetHandle(preexistingHandle);
    }

    protected override bool ReleaseHandle() => Native.CloseServiceHandle(handle);
}
