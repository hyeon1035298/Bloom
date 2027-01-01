using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// 설정 › AI 채팅's omp lines: the chat's model and thinking level (under 기본 while new chats use omp, else folded),
/// the quick jobs' model (번역 · AI 빠른 동작), web search, and under 다른 AI와 고급 where omp is and its model list
/// (SettingsView.OmpModels.cs).
internal sealed partial class SettingsView
{
    /// The model menus' last choice: a model typed by hand in a field that opens under the menu.
    private const string TypeModel = "\u0001type";

    private string? ompTyping; // the menu whose field is open: "chat" or "fast"
    private bool ompListOpen; // omp 모델 목록 · N개 is open

    /// An omp model from the list (OmpModelList) or, last, 직접 입력… which opens a field under it for provider/model.
    private void OmpModelPick(string which, string title, LineWords sub, string value, Action<string> set, string filter)
    {
        var options = collected is null ? ListOptions(value).Append((TypeModel, Tr("직접 입력…", "Custom Input…"), Tr("목록에 없는 모델을 제공자/모델로 적습니다", "Enter an unlisted model as provider/model"))).ToArray() : [];
        Menu(title, sub, options, value, v =>
        {
            if (v == TypeModel) ompTyping = which;
            else
            {
                set(v);
                ompTyping = null;
            }
            RebuildSoon(); // the levels follow the model; the field opens or closes
        }, filter);
        if (ompTyping != which && collected is null) return;
        Field(Tr("모델 직접 입력", "Custom Model"), Hover(Tr("omp 모델 목록에 없는 모델 (제공자/모델). 비우면 omp 기본 모델을 씁니다", "Model not in the omp list (provider/model). Leave blank for omp default")), value.Length > 0 ? value : null, "provider/model",
            v =>
            {
                set(v);
                ompTyping = null;
            }, filter, v => v.Length == 0 || v.Contains('/') ? null : Tr("제공자/모델 모양이어야 합니다", "Must be in provider/model format"));
    }

    /// The chat's model and level: 모델 and 생각 수준 under 기본 while new chats use omp (`primary`), else with omp's name.
    private void OmpChatRows(Settings s, bool primary, List<(bool, Action)> list, string filter)
    {
        string chatId = AiModels.Omp(s.OmpChatModel);
        list.Add((s.OmpChatModel != Defaults.OmpChatModel, () =>
            OmpModelPick("chat", primary ? NewChatModel : Tr("omp 채팅 모델", "omp Chat Model"), Hover(Tr("새 대화의 기본값입니다. 비우면 omp 기본 모델을 쓰며 대화 중에는 Ctrl+M", "Default for new chats. Leave blank for omp default, Ctrl+M during chat")),
                s.OmpChatModel, v => s.OmpChatModel = v, filter)));
        if (AiModels.HasEffort(chatId))
            list.Add((s.OmpChatEffort != Defaults.OmpChatEffort, () =>
                Choice(primary ? Tr("생각 수준", "Thinking Level") : Tr("omp 채팅 생각 수준", "omp Chat Thinking Level"), Hover(Tr("모델마다 단계가 다릅니다 (대화 중 Ctrl+E)", "Available levels vary by model (Ctrl+E during chat)")),
                    AiModels.Efforts(chatId).Select(e => (e, AiModels.EffortName(e))).ToArray(), AiModels.Fit(chatId, s.OmpChatEffort), v => s.OmpChatEffort = v, filter)));
    }

    /// omp's chats may search the web; what they may do on the PC is Bloom's (설정 › PC 작업 · MCP).
    private void OmpSearchRow(Settings s, string filter)
    {
        SwitchRow(Tr("omp 채팅에서 웹 검색", "Web Search in omp Chat"), Hover(Tr("omp의 파일 읽기와 쓰기, 명령 실행은 막습니다. Bloom의 PC 작업과 켠 MCP 서버는 PC 작업과 MCP에서 정합니다.", "Blocks omp file read/write and command execution. Configure Bloom PC actions and active MCP servers in PC actions and MCP.")), s.OmpSearch, v =>
        {
            s.OmpSearch = v;
            host.Chats.EndAll(); // omp reads its tools when the session starts
        }, filter);
    }

    /// Under 다른 AI와 고급: where omp is (or its installation), its path, and omp 모델 목록 · N개, whose Enter opens the
    /// list's editor under it.
    private void OmpMore(Settings s, string? exe, List<(bool, Action)> more, string filter)
    {
        if (exe is not null)
        {
            string at = Demo.On ? Tr("설치됨", "Installed") : exe; // recording mode: no path with the account name
            more.Add((false, () => Add("omp", Hover(at + Tr(", 로그인해 둔 모델로 답합니다", ", replies with the signed-in model"), at), null, null, null, filter)));
        }
        else if (collected is null && s.AiProvider != "omp") // picked, its line stands under the choice; the catalog has it in 설정 › AI 계정
            more.Add((false, () => SetupLine("omp", filter)));
        more.Add((s.OmpPath is not null, () =>
            Field(Tr("omp 경로", "omp Path"), Hover(Tr("비워 두면 PATH에서 찾습니다", "Leave blank to search in PATH")), s.OmpPath, "C:\\...\\omp.exe", v => s.OmpPath = v.Length == 0 ? null : v, filter,
                v => File.Exists(v) ? null : Tr("파일이 없습니다. 경로를 확인하세요.", "File not found. Check the path."))));
        if (exe is null && collected is null) return; // nothing to list until omp is there
        more.Add((false, () =>
        {
            int n = OmpModelList.Items.Count;
            Add(Tr($"omp 모델 목록 ({n}개)", $"omp model list ({n})"), ompListOpen ? Tr("닫기", "Close") : Unsaid(Tr("모델 메뉴에 보이는 omp 모델", "omp models shown in the model menu")), null, () =>
            {
                ompListOpen = !ompListOpen;
                RebuildSoon();
            }, null, filter);
            if (ompListOpen || collected is not null || filter.Length > 0) PageOmpModels(s, filter);
        }
        ));
    }
}
