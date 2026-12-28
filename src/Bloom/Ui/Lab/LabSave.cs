using System;
using System.IO;
using Bloom.Core;

namespace Bloom.Ui;

/// PNG 저장 on a job's screen: a picture the session has, copied to where the user picks.
internal static class LabSave
{
    /// `name`: the file name offered.
    public static void Png(ILabHost host, string file, string name)
    {
        if (LabFileDialog.SavePng(host.Owner, Tr("PNG 저장", "Save PNG"), name) is not { } target) return;
        try
        {
            AtomicFile.Copy(file, target);
            host.Toast(Tr("저장됨", "Saved"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("lab picture save", e);
            host.Toast(Tr("저장하지 못했습니다. 다른 위치를 고르세요.", "Could not save. Pick another location."));
        }
    }
}
