using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Bloom.Ocr;

/// The Visual C++ runtime ONNX Runtime was built for. The one in Windows is what some installer last put there: older,
/// ONNX Runtime doesn't start. So a packaged Bloom has a copy (Ocr\Runtime, put there by tools\package.ps1), and the OCR
/// reader loads it first where Windows' is missing or older. In the reader alone: in Bloom's own process the shell's and
/// the input methods' libraries would get it too.
internal static class OcrRuntime
{
    /// Each after those it needs itself.
    private static readonly string[] Files = ["vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll"];

    private static string Folder => Path.Combine(AppContext.BaseDirectory, RapidOcr.Folder, "Runtime");

    /// Called before ONNX Runtime is loaded: a library already in the process is the one its imports get.
    public static void Load()
    {
        string own = Folder;
        if (!Needed(Environment.SystemDirectory, own)) return;
        try
        {
            foreach (string file in Files) NativeLibrary.Load(Path.Combine(own, file));
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException)
        {
            Console.Error.WriteLine($"{e.GetType().Name}: {e.Message}"); // Windows' own may still do
        }
    }

    /// Whether the folder `own` has the whole runtime and `system` lacks a part of it or has an older one.
    internal static bool Needed(string system, string own)
    {
        var ours = Files.Select(f => VersionOf(own, f)).ToArray();
        return !ours.Contains(null) && Files.Zip(ours).Any(p => VersionOf(system, p.First) is not { } there || there < p.Second);
    }

    private static Version? VersionOf(string folder, string file)
    {
        string path = Path.Combine(folder, file);
        if (!File.Exists(path)) return null;
        var v = FileVersionInfo.GetVersionInfo(path);
        return new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart);
    }
}
