namespace Bloom.Search;

/// What each of Bloom's commands does, in a sentence or two, for the preview beside a search. The list's row has only the
/// command's short line (SysEntry.Subtitle).
internal static class CommandAbout
{
    public static string TimerExample => Tr("10분 타이머, 3시 반 회의", "10m timer, 3:30 meeting");

    public static string? Of(string id) => id switch
    {
        "cmd:ai" => Tr("대화 창을 열어 새로 묻거나 이전 대화를 이어 갑니다", "Opens the chat window for a new question or a past chat"),
        "cmd:lab" => Tr("이미지를 프롬프트로 바꾸고, 글자를 검사하고, 스타일을 뽑고, 기기 프레임을 씌웁니다", "Turns an image into a prompt, checks type, extracts a style and adds a device frame"),
        "cmd:threads" => Tr("지난 대화 이어가기", "Continue past conversations"),
        "cmd:files" => Tr("모든 드라이브의 파일과 폴더를 이름으로 찾습니다", "Finds files and folders on every drive by name"),
        "cmd:everything" => Tr("Everything 창을 열어 파일을 찾습니다", "Opens the Everything window to find files"),
        "cmd:clipboard" => Tr("복사했던 텍스트, 이미지, 파일을 다시 붙여넣습니다", "Pastes text, images and files you copied before"),
        "cmd:calendar" => Tr("알림과 타이머를 달력에서 날짜별로 봅니다", "Shows reminders and timers by day on a calendar"),
        "cmd:processes" => Tr("CPU와 메모리를 많이 쓰는 프로그램을 찾아 끝냅니다. 응답 없는 프로그램도 끝낼 수 있습니다.", "Finds programs that use a lot of CPU or memory and ends them. Programs that stopped responding can be ended too."),
        "cmd:space" => Tr("드라이브를 지도로 그려 공간을 많이 차지하는 파일과 폴더를 정리합니다", "Draws a drive as a map to find and clean up the files and folders that take the most space"),
        "cmd:commands" => Tr("스크립트와 상용구를 이름이나 단축어로 실행합니다", "Runs scripts and snippets by name or keyword"),
        "cmd:quicklinks" => Tr("단축어 뒤에 검색어를 적으면 그 사이트에서 찾습니다", "Type a keyword and a query to search that site"),
        "cmd:lens" => Tr("화면 영역을 골라 AI에게 묻거나 번역하고, 글자를 복사하거나 캡처합니다", "Pick part of the screen to ask AI about it, translate it, copy its text or capture it"),
        "cmd:capture" => Tr("고른 영역에 펜이나 형광펜으로 표시한 뒤 복사합니다. 붙여넣을 곳에서 Ctrl+V를 누르세요.", "Mark the part you pick with a pen or highlighter, then copy it. Press Ctrl+V where you want it."),
        "cmd:captures" => Tr("캡처 찾기", "Search captures"),
        "cmd:pin" => Tr("고른 영역을 이미지로 떠서 다른 창 위에 띄워 둡니다", "Keeps the part you pick on top of other windows as a picture"),
        "cmd:record" => Tr("고른 영역을 영상으로 녹화합니다. 시스템 소리와 마이크를 함께 담을 수 있고, 동영상 폴더의 Screen Recordings에 저장됩니다.", "Records the part you pick as a video, with system sound and the microphone if you want. It is saved to Screen Recordings in your Videos folder."),
        "cmd:timer" => TimerExample,
        "cmd:color" => Tr("화면에서 색을 찍어 HEX, RGB, HSL로 복사합니다", "Picks a color from the screen and copies it as HEX, RGB or HSL"),
        "cmd:notes" => Tr("적는 대로 저장되고 런처 옆에 붙여 둘 수 있습니다", "Saved as you type, and can stay beside the launcher"),
        "cmd:player" => Tr("재생 중인 곡과 대기열을 작은 창에서 조절합니다. JRiver, foobar2000, MusicBee도 지원합니다.", "Controls the current song and the queue in a small window. Works with JRiver, foobar2000 and MusicBee too."),
        "cmd:board" => Tr("이미지, 색, 마크다운을 한 보드에 모아 둡니다. 최근에 쓴 보드가 열립니다.", "Keeps images, colors and Markdown together on a board. The board you used last opens."),
        "cmd:tools" => Tr("고른 도구를 런처 옆 창으로 붙입니다", "Puts the tool you pick beside the launcher"),
        "cmd:windows" => Tr("열린 창을 이름으로 찾아 앞으로 가져옵니다", "Finds an open window by name and brings it to the front"),
        "cmd:layout" => Tr("활성 창을 화면의 한쪽이나 가운데로 옮깁니다", "Moves the active window to a side or the middle of the screen"),
        "cmd:winget" => Tr("winget과 Microsoft Store에서 앱을 찾아 설치합니다", "Finds apps in winget and Microsoft Store and installs them"),
        "cmd:emoji" => Tr("한국어나 영어로 찾아 앞의 창에 바로 붙여넣습니다", "Search in Korean or English and paste into the active window"),
        "cmd:recent" => Tr("Windows가 기억하는 최근에 연 파일과 폴더입니다", "The files and folders Windows remembers you opened"),
        "cmd:system" => Tr("다크 모드, 소리, 블루투스, Wi-Fi, 절전 같은 Windows 기능을 켜고 끕니다", "Turns Windows features such as dark mode, sound, Bluetooth, Wi-Fi and sleep on and off"),
        "cmd:quick" => Tr("선택하거나 복사한 글을 AI가 요약하고 번역하고 다듬습니다", "AI summarizes, translates or polishes the text you selected or copied"),
        "cmd:inbox" => Tr("끝난 작업, 승인 대기, 명령 결과를 한곳에 모읍니다", "Finished tasks, approvals and command results in one place"),
        "cmd:welcome" => Tr("처음 설정과 사용 안내를 다시 봅니다", "Shows the first setup and the guide again"),
        "cmd:export" => Tr("설정, 즐겨찾기, 앱 이름, 브라우저 바로 가기를 파일 하나로 저장합니다", "Saves settings, favorites, app names and browser shortcuts to one file"),
        "cmd:import" => Tr("내보낸 파일에서 설정과 즐겨찾기를 다시 불러옵니다", "Brings settings and favorites back from an exported file"),
        "cmd:taskbar" => Tr("작업표시줄에서 폴더, 사용량, 아이콘을 눌러 바로 바꿉니다", "Click a folder, the usage or an icon on the taskbar to change it there"),
        "cmd:settings" => Tr("Bloom의 모양, 단축키, AI, 도구를 바꿉니다", "Changes how Bloom looks, its shortcuts, AI and tools"),
        "cmd:reindex" => Tr("설치된 앱을 다시 불러옵니다. 새로 설치한 앱이 보이지 않을 때 쓰세요.", "Reads the installed apps again. Use it when a new app does not show up."),
        "cmd:lock" => Tr("Windows를 잠급니다. 열어 둔 앱은 그대로 유지됩니다.", "Locks Windows. Your open apps stay as they are."),
        "cmd:restart" => Tr("PC를 다시 시작합니다. 실행 전에 한 번 더 확인합니다.", "Restarts the PC. Asks once more first."),
        "cmd:shutdown" => Tr("PC를 끕니다. 실행 전에 한 번 더 확인합니다.", "Turns off the PC. Asks once more first."),
        "cmd:quit" => Tr("Bloom을 종료합니다. 다시 열기 전까지 단축키가 작동하지 않습니다.", "Quits Bloom. Its shortcuts do not work until you start it again."),
        _ => null,
    };
}
