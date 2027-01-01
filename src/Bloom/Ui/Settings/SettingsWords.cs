using System.Collections.Generic;
using Bloom.Core;

namespace Bloom.Ui;

/// The words people have for a setting that its line does not say ("다크 모드", "글씨", "방해 금지"), for both searches. By the
/// line's name as it is shown, or by the key of an add-on's setting. Korean and English whatever the language, as search
/// keywords are.
internal static class SettingsWords
{
    private static (string Language, Dictionary<string, string[]> Words)? table;

    /// The words for a line, none for most.
    public static string[] Of(string line)
    {
        if (table?.Language != Code) table = (Code, Table());
        return table.Value.Words.GetValueOrDefault(line) ?? [];
    }

    // each word or phrase between two commas is found from its own beginning
    private static Dictionary<string, string[]> Table()
    {
        var words = new Dictionary<string, string[]>();
        void For(string line, string said) => words[line] = said.Split(", ");

        // how Bloom looks
        For(Tr("스타일", "Style"), "모양, 디자인, 스킨, 외관, 꾸미기, look, design, skin, appearance");
        For(Tr("화면 모드", "Color Mode"), "다크 모드, 라이트 모드, 야간, 밤, 검은 화면, 어두운 화면, 하얀 화면, 밝은 화면, 배경 색, dark mode, light mode, night mode");
        // and what the language shown calls a color: アクセントカラー does not have 色 in it
        For(Tr("강조색", "Accent color"), Tr("색", "Color") + ", 색, 색상, 색깔, 포인트 색, 컬러, 분홍, 핑크, 보라, 파랑, 초록, 주황, 노랑, 회색, accent, highlight, pink, purple, blue, green, orange, yellow");
        For(Tr("유리 효과", "Glass Effect"), "투명, 반투명, 비침, 블러, 흐림, 흐리게, 글래스, transparent, translucent, blur, acrylic");
        For(Tr("창 투명도", "Window Transparency"), "유리 투명도, 반투명, 비침, 투명하게, 불투명, 블러, 흐림, glass transparency, opacity, see-through, blur");
        For(Tr("카드 투명도", "Card transparency"), "반투명, 비침, 투명하게, 불투명, 블록 투명도, opacity, see-through");
        For(Tr("글자와 창 크기", "Text and Window Size"), "글자 크기, 글씨, 폰트, 확대, 축소, 배율, 크게, 작게, 화면 크기, 채팅 글자 크기, font size, scale, zoom, bigger, smaller");
        For(Tr("게이지 모양", "Gauge Style"), "점, 점선, 줄, 막대, 눈금, 고리, 진행 바, dots, bar, ring, progress bar");
        For(Tr("홈 사용량 모양", "Usage style on Home"), "점, 점선, 막대, 고리, 게이지, 그래프, 위젯, dots, bar, ring, gauge, graph, widget");
        For(Tr("보여 줄 값", "Display Value"), "남은 양, 남은 사용량, 쓴 양, 퍼센트, remaining, used, percent");

        // what moves
        For(Tr("애니메이션", "Animations"), "움직임, 움직임 줄이기, 모션, 전환 효과, 효과 끄기, 부드럽게, 느리게, 멀미, motion, reduce motion, transitions");
        For(Tr("초당 애니메이션 횟수", "Animation Frame Rate"), "프레임, fps, 주사율, 부드럽게, 끊김, 배터리, refresh rate, smooth, battery");
        For("autohide.slide", "애니메이션, 모션, 태스크바, animation, motion");
        For("island.morph", "애니메이션, 모션, animation, motion");
        For("autohide.animation", "애니메이션 속도, 빠르게, 느리게, speed, faster, slower");

        // how it opens and runs
        For(Tr("Win 키로 열기", "Open with Win Key"), "여는 키, 여는 단축키, 윈도우 키, 시작 키, 호출, windows key, start key, hotkey");
        For(Tr("Alt + Space로 열기", "Open with Alt + Space"), "여는 키, 여는 단축키, 호출, hotkey");
        For(Tr("다른 키로 열기", "Open with Another Key"), "여는 키, 여는 단축키, 호출, 컨트롤 스페이스, hotkey, ctrl space");
        For(Tr("Windows 시작 시 실행", "Launch at Windows Startup"), "자동 실행, 시작 프로그램, 시작할 때 실행, 윈도우 시작, 부팅, 켜질 때, autostart, startup program, boot");
        For(Tr("GPU로 그리기 (실험적)", "GPU Rendering (Experimental)"), "성능, 느려요, 렉, 버벅임, 끊김, 가속, performance, slow, lag, acceleration");
        For(Tr("지금 Bloom이 쓰는 메모리", "Current Bloom Memory Usage"), "성능, 램, 용량, 느려요, performance, ram");
        For("언어 (Language)", "영어로, 한글, 언어 바꾸기, korean, japanese, chinese");
        For(Tr("켤 때 업데이트 확인", "Check for updates on startup"), "자동 업데이트, 업데이트 끄기, auto update");
        For(Tr("Bloom 둘러보기", "Bloom Tour"), "튜토리얼, 처음 설정, 사용법, 도움말, tutorial, first setup, help, how to use");

        // the launcher and the tools
        For(Tr("런처 창 크기", "Launcher Window Size"), "런처 크기, 창 크게, 창 작게, resize");
        For(ResultOrder.GroupTitle, "검색 순서, 순서 바꾸기, sort");
        For(Tr("숨긴 검색 결과", "Hidden Search Results"), "제외, 검색에서 빼기, exclude, unhide");
        For(Tr("링크를 열 브라우저", "Browser for Opening Links"), "기본 브라우저, 크롬, 엣지, 웨일, default browser");
        For(Tr("북마크 폴더 추가…", "Add Bookmark Folder…"), "북마크 가져오기, 즐겨찾기 가져오기, import bookmarks");
        For(Tr("컬러 피커", "Color Picker"), "색 뽑기, 색 추출, 스포이트, eyedropper");
        For(Tr("캡처 저장 폴더", "Capture folder"), "캡처 저장 위치, 스크린샷 폴더, screenshots");

        // the notices
        For(Tr("작업 알림", "Task Notifications"), "방해 금지, 조용히, 알림 끄기, 무음, 배너, do not disturb, mute, banner");
        For(Tr("보이는 시간", "Duration"), "알림 시간, 사라지는 시간, how long");
        For(Tr("조용한 시간", "Quiet Hours"), "방해 금지, 조용히, 야간, 밤, 알림 끄기, 알림 시간, 자는 시간, 취침, do not disturb, dnd, night, sleep, notification hours");
        For(Tr("효과음", "Sound effect"), "알림 소리, 소리 끄기, 조용히, 무음, mute, silent");
        For(Tr("새로 받는 간격", "Refresh Interval"), "새로고침, 사용량 새로고침, update interval");

        // what is kept
        For(Tr("설정 내보내기", "Export Settings"), "새 컴퓨터, 새 PC, 이사, 옮기기, 동기화, 백업, new computer, move, sync, backup");
        For(Tr("설정 불러오기", "Import Settings"), "새 컴퓨터, 새 PC, 이사, 옮기기, 동기화, 복원, new computer, move, sync, restore");
        For(Tr("설정 기본값으로", "Reset Settings to Default"), "초기화, 원래대로, 처음 상태, 리셋, 되돌리기, factory settings");

        // the add-ons
        For("size", "작업표시줄 크기, 아이콘 크기, 작업표시줄 간격, taskbar size, icon size"); // the pictures over the numbers
        For("size.taskbarHeight", "두께, 태스크바 크기, thickness");
        For("size.iconSpacing", "여백, 태스크바 간격, gap, padding");
        For("usage.gapBefore", "간격, 여백, 태스크바 간격, gap, padding");
        For("usage.gapAfter", "간격, 여백, 태스크바 간격, gap, padding");
        For("awake.display", "화면 안 꺼지게, 화면 보호기, 화면 꺼짐, 절전, screen saver, sleep");
        return words;
    }
}
