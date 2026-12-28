using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Bloom.Native;

/// The shell hands PostDeleteItem the actual item in the bin. Keep that item for the one reverse
/// move; don't run Explorer's global Undo, look up a display name, or edit the bin's metadata.
internal sealed class RecycledItem(Func<bool>? stillSelected = null)
{
    private const uint RecycleOnDelete = 0x80000, AddUndoRecord = 0x20000000, NoConfirmation = 0x10, WantNukeWarning = 0x4000;
    private const uint RenameOnCollision = 8, NoErrorUi = 0x400, EarlyFailure = 0x100000;
    private readonly Receipt receipt = new(stillSelected);

    public bool Take(string path) =>
        Run(RecycleOnDelete | AddUndoRecord | NoConfirmation | WantNukeWarning, op => op.DeleteItem(Item(path), receipt))
        && receipt.Item is not null && !Path.Exists(path);

    public string? PathOf(SafeFileHandle before)
    {
        if (receipt.Item is null || before.IsInvalid) return null;
        var name = new char[32768];
        uint n = GetFinalPathNameByHandleW(before, name, (uint)name.Length, 0);
        return n > 0 && n < name.Length ? new string(name, 0, (int)n) : null;
    }

    public bool Restore(string path) =>
        receipt.Item is { } item && Path.GetDirectoryName(path) is { } folder && !Path.Exists(path)
        && Run(RenameOnCollision | NoErrorUi | EarlyFailure,
            op => op.MoveItem(item, Item(folder), Path.GetFileName(path), IntPtr.Zero));

    private static IShellItem Item(string path)
    {
        Marshal.ThrowExceptionForHR(ShellCom.SHCreateItemFromParsingName(path, IntPtr.Zero, ShellCom.IID_IShellItem, out var p));
        try { return (IShellItem)Marshal.GetObjectForIUnknown(p); }
        finally { Marshal.Release(p); }
    }

    private static bool Run(uint flags, Action<IOperation> queue)
    {
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"), throwOnError: true)!;
            var op = (IOperation)Activator.CreateInstance(type)!;
            try
            {
                op.SetOperationFlags(flags);
                queue(op);
                op.PerformOperations();
                op.GetAnyOperationsAborted(out bool aborted);
                return !aborted;
            }
            finally { Marshal.ReleaseComObject(op); }
        }
        catch (Exception ex)
        {
            Core.Log.Error("shell recycle", ex);
            return false;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, [Out] char[] path, uint size, uint flags);

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOperation
    {
        void Advise(IntPtr sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage(IntPtr message);
        void SetProgressDialog(IntPtr dialog);
        void SetProperties(IntPtr properties);
        void SetOwnerWindow(IntPtr window);
        void ApplyPropertiesToItem(IntPtr item);
        void ApplyPropertiesToItems(IntPtr items);
        void RenameItem(IntPtr item, IntPtr name, IntPtr sink);
        void RenameItems(IntPtr items, IntPtr name);
        void MoveItem(IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
        void MoveItems(IntPtr items, IntPtr folder);
        void CopyItem(IntPtr item, IntPtr folder, IntPtr name, IntPtr sink);
        void CopyItems(IntPtr items, IntPtr folder);
        void DeleteItem(IShellItem item, IProgress sink);
        void DeleteItems(IntPtr items);
        void NewItem(IntPtr folder, uint attributes, IntPtr name, IntPtr template, IntPtr sink);
        void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IProgress
    {
        void StartOperations();
        void FinishOperations(int result);
        void PreRenameItem(uint flags, IntPtr item, IntPtr name);
        void PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr created);
        void PreMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name);
        void PostMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr created);
        void PreCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name);
        void PostCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr created);
        [PreserveSig] int PreDeleteItem(uint flags, IntPtr item);
        void PostDeleteItem(uint flags, IntPtr item, int result, IShellItem? created);
        void PreNewItem(uint flags, IntPtr folder, IntPtr name);
        void PostNewItem(uint flags, IntPtr folder, IntPtr name, IntPtr template, uint attributes, int result, IntPtr created);
        void UpdateProgress(uint total, uint done);
        void ResetTimer();
        void PauseTimer();
        void ResumeTimer();
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class Receipt(Func<bool>? stillSelected) : IProgress
    {
        public IShellItem? Item { get; private set; }
        // TSF_DELETE_RECYCLE_IF_POSSIBLE. A permanent delete is not a substitute for a recycle.
        public int PreDeleteItem(uint flags, IntPtr item) =>
            (flags & 0x80) != 0 && (stillSelected is null || stillSelected()) ? 0 : unchecked((int)0x80004004);
        public void PostDeleteItem(uint flags, IntPtr item, int result, IShellItem? created)
        {
            if (result >= 0) Item = created;
        }
        public void StartOperations() { }
        public void FinishOperations(int result) { }
        public void PreRenameItem(uint flags, IntPtr item, IntPtr name) { }
        public void PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr created) { }
        public void PreMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name) { }
        public void PostMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr created) { }
        public void PreCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name) { }
        public void PostCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr created) { }
        public void PreNewItem(uint flags, IntPtr folder, IntPtr name) { }
        public void PostNewItem(uint flags, IntPtr folder, IntPtr name, IntPtr template, uint attributes, int result, IntPtr created) { }
        public void UpdateProgress(uint total, uint done) { }
        public void ResetTimer() { }
        public void PauseTimer() { }
        public void ResumeTimer() { }
    }
}
