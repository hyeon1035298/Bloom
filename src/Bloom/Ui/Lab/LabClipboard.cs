using System;
using System.Windows.Media.Imaging;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// Copying from a lab screen: text or a picture on the clipboard, a notice when it could not be done, and the 복사됨 a
/// key or chip shows for a moment after it was.
internal static class LabClipboard
{
    /// How long 복사됨 stays before the key's own word comes back.
    public static readonly TimeSpan FlashFor = TimeSpan.FromMilliseconds(1400);

    public static string Done => Tr("복사 완료", "Copied");

    /// `text` on the clipboard; the host says so when it could not be.
    public static bool Text(ILabHost host, string text)
    {
        bool ok = Launch.Copy(text);
        if (!ok) host.Toast(Launch.Copied(false, ""));
        return ok;
    }

    /// The picture in `file` on the clipboard, as a bitmap and its PNG; the host says so when it could not be.
    public static bool Picture(ILabHost host, string file)
    {
        if (PictureFiles.Load(file) is not BitmapSource picture)
        {
            host.Toast(Tr("이미지를 읽지 못했습니다.", "Could not read the picture."));
            return false;
        }
        bool ok = Launch.CopyImage(picture, file);
        if (!ok) host.Toast(Launch.Copied(false, ""));
        return ok;
    }
}
