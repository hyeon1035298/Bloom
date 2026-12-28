using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// Recent captures are file rows, but Enter copies the picture, not the file or its path.
internal sealed partial class Engine
{
    internal List<Section> CapturesView(string text, List<(ResultItem Item, MatchTarget Match)>? pictures, bool unavailable)
    {
        var list = new Section(Tr("최근 캡처", "Recent Captures"));
        if (pictures is null)
        {
            list.Empty = new(G.Camera, Tr("불러오는 중…", "Loading…"), Working: true);
            return [list];
        }
        var q = new Query(text);
        foreach (var (item, match) in pictures)
            if (q.IsEmpty || Matcher.Score(q, match) > 0) list.Items.Add(item);
        string check = Tr("설정에서 캡처 저장 폴더를 확인하세요", "Check the capture folder in Settings");
        list.Note = unavailable ? check : Tr($"{list.Items.Count}개", $"{list.Items.Count}");
        if (list.Items.Count == 0)
        {
            if (unavailable)
                list.Empty = new(G.Folder, Tr("폴더를 찾지 못했습니다", "Folder not found"), check, Steps:
                [
                    new() { Title = Tr("다시 시도", "Try again"), StayOpen = true, Run = host.Window.ReloadCaptures },
                    new() { Title = Tr("설정 열기", "Open Settings"), Run = () => host.OpenSettings("tools", Tr("캡처 저장 폴더", "Capture folder")) },
                ]);
            else if (q.IsEmpty)
                list.Empty = new(G.Camera, Tr("캡처가 없습니다", "No captures yet"),
                    Steps: [new() { Title = Tr("화면 캡처", "Screen Capture"), Run = () => host.StartLens("capture") }]);
            else
                list.Empty = new(G.Search, Tr($"‘{text.Trim()}’ 파일이 없습니다", $"No files match ‘{text.Trim()}’"),
                    Steps: [new() { Title = Tr("최근 캡처", "Recent Captures"), StayOpen = true, Run = () => host.OpenView(Mode.Captures) }]);
        }
        return [list];
    }

    internal ResultItem CaptureItem(RecentCapture picture, CancellationToken stop)
    {
        string path = picture.File, name = Path.GetFileName(path);
        var at = picture.WrittenUtc.ToLocalTime();
        void Run(string kind) => _ = UseCapture(picture, kind, stop);
        ActionItem Step(string kind, string title, char glyph, string? keys = null) =>
            new() { Title = title, Glyph = glyph, Keys = keys, StayOpen = true, Run = () => Run(kind) };
        List<ActionItem> Steps() =>
        [
            Step("draw", Tr("그리기", "Draw"), G.Pen),
            Step("pin", Tr("화면에 고정", "Pin to screen"), G.Pin),
            Step("text", Tr("글자 복사", "Copy text"), G.Copy),
        ];
        List<ActionItem> More()
        {
            var actions = Steps();
            actions.Add(Step("translate", Tr("번역", "Translate"), G.Globe));
            if (Features.On("chat")) actions.Add(Step("ask", Tr("AI에게 묻기", "Ask AI"), G.Chat, "Tab"));
            if (Features.On("board")) actions.Add(Step("board", Tr("보드로 보내기", "Send to board"), G.Board));
            var reveal = Step("reveal", Tr("폴더에서 보기", "Show in folder"), G.Folder, "Ctrl+Enter");
            reveal.Group = ActionGroup.Item;
            actions.Add(reveal);
            actions.Add(RecycleAction(path, name, () => Run("recycle")));
            return actions;
        }
        return new ResultItem
        {
            Id = "capture:" + path,
            Kind = ItemKind.File,
            Data = picture,
            Title = name,
            Subtitle = $"{Day(at)} {at:HH:mm:ss}",
            Accessory = picture.Lens ? "Bloom Lens" : Size(picture.Bytes),
            Tip = path,
            Icon = IconSpec.Of(G.Camera),
            PrimaryGlyph = G.Copy,
            PrimaryLabel = Tr("그림 복사", "Copy Image"),
            StayOpen = true,
            Run = () => Run("copy"),
            Steps = Steps,
            MoreActions = More,
            ReadDetail = () => !stop.IsCancellationRequested && picture.Current()
                // The usual names all start with "Bloom yyyy-MM-dd". Give consecutive picks distinct headings even in a narrow pane.
                ? new Search.Detail { Image = path, Title = at.ToString("HH:mm:ss", Lang.Culture), About = name }
                    .Add(Tr("위치", "Location"), Short(Path.GetDirectoryName(path)!))
                    .Add(Tr("고친 때", "Modified"), Day(at))
                    .Add(Tr("크기", "Size"), Size(picture.Bytes))
                : new Search.Detail { Text = DocHandoff.Refused },
        };
    }

    private int captureAction;

    /// Check the selection again after the read. In particular, a delayed drive must not open a window over
    /// another view or replace the clipboard after a newer choice.
    private async Task UseCapture(RecentCapture picture, string kind, CancellationToken stop)
    {
        int mine = ++captureAction;
        bool Current() => mine == captureAction && !stop.IsCancellationRequested && ReferenceEquals(host.Window.Selected?.Data, picture);
        try
        {
            if (!Current()) return;
            if (!await Task.Run(picture.Current, stop))
            {
                if (!Current()) return;
                host.Window.ReloadCaptures();
                host.Window.ShowToast(DocHandoff.Refused);
                return;
            }
            if (!Current()) return;
            switch (kind)
            {
                case "recycle":
                    RecycleFile(picture.File, Path.GetFileName(picture.File), picture.Current);
                    break;
                case "reveal":
                case "board":
                    using (await Task.Run(picture.Open, stop))
                    {
                        if (!Current()) return;
                        host.Window.Dismiss();
                        if (kind == "board") host.SendImageToBoard(picture.File);
                        else Launch.Reveal(picture.File);
                    }
                    break;
                default:
                    await host.UseCapture(picture, kind, Current);
                    break;
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception e)
        {
            Log.Error("open capture", e);
            if (Current()) host.Window.ShowToast(DocHandoff.Refused);
        }
    }
}
