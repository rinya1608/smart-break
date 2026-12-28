using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace SmartBreak.App;

internal static class TickTickCredentials
{
    private const string Target = "SmartBreak/TickTick";
    private const uint Generic = 1;
    private const uint LocalMachine = 2;
    private const int NotFound = 1168;

    internal static string? Read()
    {
        if (!CredRead(Target, Generic, 0, out var pointer))
        {
            int error = Marshal.GetLastWin32Error();
            return error == NotFound ? null : throw new Win32Exception(error);
        }

        try
        {
            var credential = Marshal.PtrToStructure<Credential>(pointer);
            return Marshal.PtrToStringUTF8(credential.Blob, checked((int)credential.BlobSize));
        }
        finally
        {
            CredFree(pointer);
        }
    }

    internal static void Write(string token)
    {
        var buffer = Encoding.UTF8.GetBytes(token);
        var pointer = Marshal.AllocCoTaskMem(buffer.Length);
        try
        {
            Marshal.Copy(buffer, 0, pointer, buffer.Length);
            var credential = new Credential
            {
                Type = Generic,
                TargetName = Target,
                Blob = pointer,
                BlobSize = (uint)buffer.Length,
                Persist = LocalMachine
            };
            if (!CredWrite(ref credential, 0))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }
        finally
        {
            Array.Clear(buffer);
            Marshal.Copy(buffer, 0, pointer, buffer.Length);
            Marshal.FreeCoTaskMem(pointer);
        }
    }

    internal static void Delete()
    {
        if (!CredDelete(Target, Generic, 0))
        {
            int error = Marshal.GetLastWin32Error();
            if (error != NotFound)
            {
                throw new Win32Exception(error);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        internal uint Flags;
        internal uint Type;
        internal string? TargetName;
        internal string? Comment;
        internal System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        internal uint BlobSize;
        internal IntPtr Blob;
        internal uint Persist;
        internal uint AttributeCount;
        internal IntPtr Attributes;
        internal string? TargetAlias;
        internal string? UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredWrite(ref Credential credential, uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern void CredFree(IntPtr credential);
}
