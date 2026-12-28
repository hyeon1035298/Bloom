using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// Extract Taste before its start: on the canvas the place for a picture or a video with a site's address under it, and
/// at the right what was put in, the AI, how often it fixes what the check finds, and 시작 with what is still missing.
internal sealed class TasteStartPage
{
    private const string Example = "https://example.com";
    private const double AddressWide = 330;

    private readonly LabSession session;
    private readonly ILabHost host;
    private readonly StudioProps page;
    private StudioText? field;
    private string typed = "";

    /// 시작 (or Enter on an address) with something to start from.
    public event Action? StartRequested;

    /// A file was put in, changed or taken out: the canvas follows.
    public event Action? FileChanged;

    public TasteStartPage(LabSession session, ILabHost host, StudioProps page)
    {
        this.session = session;
        this.host = host;
        this.page = page;
        Paint();
    }

    /// The picture or video put in; null for none.
    public string? File { get; private set; }

    /// What a run starts from: the file, else the address when it is one; null for nothing yet.
    public (TasteSource Source, string Input)? Input =>
        File is { } file && TasteMedia.Kind(file) is { } kind ? (kind, file) : TasteMedia.Address(typed) is { } address ? (TasteSource.Url, address) : null;

    /// 시작 can be pressed: something to start from is in, and there is a browser to measure and check with.
    public bool Ready => Input is not null && HeadlessBrowser.Available;

    public bool Take(IReadOnlyList<string> files)
    {
        if (files.FirstOrDefault(f => TasteMedia.Kind(f) is not null) is not { } file) return false;
        Put(file);
        return true;
    }

    public void TakeAddress(string address)
    {
        typed = address;
        Put(null);
    }

    private void Put(string? file)
    {
        File = file;
        Paint();
        FileChanged?.Invoke();
    }

    private void Pick()
    {
        string filter = TasteMedia.Filter(TasteSource.Picture) + "|" + TasteMedia.Filter(TasteSource.Video);
        if (LabFileDialog.Open(host.Owner, Tr("이미지나 영상", "Picture or video"), filter) is { } file) Take([file]);
    }

    /// What lies over the canvas: the drop place with the address, or a video's name; null for a picture, which stands on
    /// the canvas itself.
    public FrameworkElement? Cover()
    {
        if (File is { } file)
            return TasteMedia.Kind(file) != TasteSource.Video ? null
                : new StudioDrop(G.Video, Path.GetFileName(file), Tr("다른 파일을 끌어다 놓으면 바뀝니다", "Drop another file to replace it"), Fits, Take, Pick);
        field = new StudioText(typed, Tr("또는 사이트 주소", "Or a site address") + " " + Example, StudioText.OneLine, StudioText.OneLine, _ => { }, lines: false) { Width = AddressWide, Margin = new Thickness(0, 18, 0, 0) };
        field.Typed += () =>
        {
            typed = field.Text;
            Foot();
        };
        field.Entered += () =>
        {
            if (Ready) StartRequested?.Invoke();
        };
        return new StudioDrop(StudioLook.PictureGlyph, Tr("이미지나 영상을 여기로 끌어다 놓기", "Drop a picture or a video here"), StudioDrop.Paste, Fits, Take, Pick, field);
    }

    private static bool Fits(IReadOnlyList<string> files) => files.Any(f => TasteMedia.Kind(f) is not null);

    private void Paint()
    {
        page.Clear().Title(LabKindText.Name(LabKind.Taste));
        if (File is { } file)
        {
            var name = StudioProps.Line(Path.GetFileName(file), Keys());
            name.ToolTip = file;
            page.Section(Tr("가져올 곳", "Take from"), null, name);
        }
        page.Section("AI", null, new StudioAiField(session, host));
        page.Section(Tr("반복 횟수", "Corrections"), null, StudioProps.Line(Tr("검사하고 고치기", "Check and fix"),
            new StudioCount(session.Rounds, LabRounds.Min, LabRounds.Max, n => session.Rounds = n),
            Tr("검사에서 나온 문제를 AI가 고치는 최대 횟수", "How many times the AI may fix what the check finds")));
        Foot();
    }

    /// 바꾸기 and 빼기 after the file's name; without one the address is asked for again.
    private StackPanel Keys()
    {
        var keys = new StackPanel { Orientation = Orientation.Horizontal };
        keys.Children.Add(StudioLook.Key(StudioLook.OpenFileGlyph, Tr("파일 바꾸기", "Change file"), _ => Pick(), 28));
        keys.Children.Add(StudioLook.Key(G.Close, Tr("파일 제거", "Remove file"), _ => Put(null), 28, mark: 10));
        return keys;
    }

    private void Foot() => page.Foot(StudioPages.Start(Missing, () => StartRequested?.Invoke(), Tr("AI가 쓰고 고치는 데 몇 분 걸릴 수 있습니다", "The AI may take a few minutes to write and fix")));

    private string? Missing => !HeadlessBrowser.Available
        ? Tr("Edge, Chrome, Brave 같은 Chromium 브라우저가 필요합니다. 설치한 뒤 다시 여세요.", "A Chromium browser (Edge, Chrome or Brave) is needed. Install one and open this again.")
        : Input is null ? Tr("이미지, 영상, 주소 중 하나를 넣으면 시작할 수 있습니다", "Add a picture, a video or an address to start") : null;
}
