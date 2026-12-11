using System;
using System.IO;
using System.Text;
using System.Threading;
using Bloom.Core;

namespace Bloom.Board.WebViewer;

/// The web review viewer a share serves at `GET /b/<boardId>` (viewer.html, built by build_viewer.mjs from src\): one
/// self-contained page with no outside fetches, put into the dll gzipped (Bloom.csproj). Read the first time a share
/// asks for it and kept for the rest of the run; a Bloom that never shares never unpacks it.
internal static class BoardWebViewerAssets
{
    public const string ResourceName = "Bloom.Board.WebViewer.viewer.html";

    private static readonly Lazy<string> Html = new(Read, LazyThreadSafetyMode.ExecutionAndPublication);

    /// The page as built (UTF-8). Throws InvalidOperationException when the build left it out.
    public static string GetHtml() => Html.Value;

    private static string Read()
    {
        using var stream = EmbeddedFile.Open(ResourceName) ?? throw new InvalidOperationException("The board web viewer (" + ResourceName + ") is not in this build.");
        using var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false);
        return reader.ReadToEnd();
    }
}
