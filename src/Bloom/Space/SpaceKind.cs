using System;
using System.Windows.Media;
using Bloom.Ui;

namespace Bloom.Space;

/// One colour key for the map, the legend and the large files. The words follow the current language.
internal sealed class SpaceKind(uint rgb, Func<string> label)
{
    private static readonly SpaceKind Video = new(0xB4476A, () => Tr("동영상", "Video"));
    private static readonly SpaceKind Picture = new(0xB37A3E, () => Tr("이미지", "Images"));
    private static readonly SpaceKind Audio = new(0x7B5AA6, () => Tr("오디오", "Audio"));
    private static readonly SpaceKind Archive = new(0x4F6E9E, () => Tr("압축", "Archives"));
    private static readonly SpaceKind Code = new(0x3F8A82, () => Tr("코드", "Code"));
    private static readonly SpaceKind Program = new(0x5E6676, () => Tr("프로그램", "Programs"));
    private static readonly SpaceKind Document = new(0x8C6A5A, () => Tr("문서", "Documents"));
    private static readonly SpaceKind Model = new(0x9A5C8E, () => "3D");
    private static readonly SpaceKind Other = new(0x6F6468, () => Tr("기타", "Other"));

    public string Label => label();

    public Brush Tint(double share) => ArtKit.B(ArtKit.Mix(0xFF000000 | ArtKit.Argb(Theme.P.Card.Color), 0xFF000000 | rgb, share));

    public static SpaceKind Of(string name) => System.IO.Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".mp4" or ".mkv" or ".mov" or ".avi" or ".webm" or ".wmv" or ".m4v" or ".prproj" => Video,
        ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".psd" or ".tif" or ".tiff" or ".bmp" or ".exr" or ".hdr" or ".tga" or ".ai" or ".heic" => Picture,
        ".mp3" or ".wav" or ".flac" or ".ogg" or ".m4a" or ".aac" => Audio,
        ".zip" or ".7z" or ".rar" or ".tar" or ".gz" or ".unitypackage" or ".iso" or ".cab" or ".msi" => Archive,
        ".cs" or ".js" or ".ts" or ".json" or ".py" or ".rs" or ".cpp" or ".h" or ".txt" or ".md" or ".xml" or ".log" or ".meta" or ".asset" or ".prefab" or ".unity" or ".mat" => Code,
        ".exe" or ".dll" or ".sys" or ".pak" or ".bin" or ".dat" or ".db" => Program,
        ".pdf" or ".docx" or ".xlsx" or ".pptx" or ".hwp" => Document,
        ".fbx" or ".blend" or ".obj" or ".vrm" or ".glb" or ".gltf" or ".spp" or ".sbsar" => Model,
        _ => Other,
    };
}
