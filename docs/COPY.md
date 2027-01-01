# Bloom copy

Bloom's copy follows [Writing: Product Copy](https://github.com/115dkk/make-interfaces-feel-better), licensed under MIT. The guide includes material adapted from [jakubkrehel/skills](https://github.com/jakubkrehel/skills), also MIT.

- Name the effect first. Explain implementation only when it helps a choice.
- Use labels, instructions, facts and results. Avoid greetings, praise, slogans, personal pronouns in labels and exclamation marks.
- Errors name the failure and the next action. Keep exceptions, command output and diagnostic codes in logs or details.
- Put the action beside the problem, or link directly to its control. Keep help short and conditional.
- Use one term per concept. Preserve product names, key names and search aliases. Localize whole templates, including variable text.
- Shorten text to fit; retain font sizes. Verify every locale and interpolation hole.

## Registers

Korean sentences use 합니다체. Status, empty states, short results and labels use noun phrases; buttons and menus have no sentence ending. Instructions end in -세요. Do not use 해요체 statements, 내 in labels, or -아/어 주다, -드리다 or -두다 for Bloom's actions. Requirements say what the reader must, may or cannot do. Korean documentation uses 합니다체 throughout.

English uses sentence case, direct verbs and short factual statements. Status and labels are noun phrases. No persona, “we,” “my” labels or exclamation marks.

Japanese sentences use です/ます; status and labels use 体言止め, and buttons use plain action names. Simplified Chinese is concise and direct, without 您, 吧, 哦, 啦 or exclamation marks. Product names and keyboard tokens remain unchanged. Search examples retain accepted Korean/English input because Bloom's parsers support those languages.

Keep prompts sent to AI unchanged. Apply this voice to authored demo responses and all interface text; user content and live AI responses retain their authors' wording.

## Empty lists

The title of an empty list is a noun phrase, 저장된 메모 없음 or No notes yet. A search without a hit says 검색된 메모 없음 or No matching notes. The next step stands on a line of its own under the title.

## Glossary

| Concept | ko | en | ja | zh |
| --- | --- | --- | --- | --- |
| Launcher | 런처 | Launcher | ランチャー | 启动器 |
| Launcher AI | 빠른 AI | Quick AI | クイック AI | 快速 AI |
| AI conversation | AI 채팅 | AI chat | AI チャット | AI 聊天 |
| Conversation entry | 대화 | Chat | チャット | 聊天 |
| Selected-text actions | AI 빠른 동작 | AI actions | AI アクション | AI 操作 |
| Tools | 도구 | Tools | ツール | 工具 |
| Favorites | 즐겨찾기 | Favorites | お気に入り | 收藏 |
| Keyboard shortcut | 단축키 | Shortcut | ショートカットキー | 快捷键 |
| Site shortcut | 사이트 바로 가기 | Site shortcut | サイトショートカット | 网站快捷方式 |
| Keyword | 단축어 | Keyword | キーワード | 关键词 |
| Custom commands | 사용자 명령 | Custom commands | カスタムコマンド | 自定义命令 |
| Snippet | 상용구 | Snippet | 定型文 | 常用语 |
| Chain | 묶음 | Chain | 連続操作 | 操作链 |
| Screen tools | Bloom Lens | Bloom Lens | Bloom Lens | Bloom Lens |
| Disk map | Bloom Space Cleaner | Bloom Space Cleaner | Bloom Space Cleaner | Bloom Space Cleaner |
| Notes | 메모 | Notes | メモ | 笔记 |
| Calculator | 계산기 | Calculator | 電卓 | 计算器 |
| Calendar | 캘린더 | Calendar | カレンダー | 日历 |
| Timer | 타이머 | Timer | タイマー | 计时器 |
| Gauge (how full something is) | 게이지 | Gauge | ゲージ | 进度条 |
| Reminder | 알림 | Reminder | リマインダー | 提醒 |
| Clipboard history | 클립보드 기록 | Clipboard history | クリップボード履歴 | 剪贴板历史 |
| Color picker | 컬러 피커 | Color picker | カラーピッカー | 取色器 |
| General page | 일반 | General | 一般 | 常规 |
| Theme page | 테마 | Theme | テーマ | 主题 |
| Animations page | 애니메이션 | Animations | アニメーション | 动画 |
| Launcher page | 런처 | Launcher | ランチャー | 启动器 |
| Features page | 기능 | Features | 機能 | 功能 |
| Shortcuts page | 단축키 | Shortcuts | ショートカットキー | 快捷键 |
| AI page | AI 채팅 | AI chat | AI チャット | AI 聊天 |
| AI accounts page | AI 계정 | AI accounts | AI アカウント | AI 账户 |
| PC actions page | PC 작업 · MCP | PC actions · MCP | PC 操作 · MCP | 电脑操作 · MCP |
| Work notifications page | 작업 알림 | Work notifications | 作業通知 | 任务通知 |
| Tools page | 도구 | Tools | ツール | 工具 |
| Add-ons page | 애드온 | Add-ons | アドオン | 插件 |
| Data page | 데이터 | Data | データ | 数据 |
| About page | 정보 | About | バージョン情報 | 关于 |
| Light, dark or system | 화면 모드 | Color Mode | カラーモード | 颜色模式 |
| Accent color | 강조색 | Accent color | アクセントカラー | 强调色 |
| Window transparency | 창 투명도 | Window Transparency | ウィンドウの透明度 | 窗口透明度 |
| Card transparency | 카드 투명도 | Card transparency | カードの透明度 | 卡片透明度 |
| Text and window size | 글자와 창 크기 | Text and Window Size | 文字とウィンドウのサイズ | 文字与窗口大小 |
| Taskbar size and spacing | 작업표시줄 크기와 간격 | Taskbar Size and Spacing | タスクバーのサイズと間隔 | 任务栏大小与间距 |
| Quiet hours | 조용한 시간 | Quiet Hours | サイレント時間 | 免打扰时段 |
| Backup and transfer | 백업과 옮기기 | Backup and Transfer | バックアップと移行 | 备份与迁移 |
| Stop an AI answer | 답변 중지 | Stop generating | 応答を停止 | 停止生成 |
| Stop a Design Lab job | 정지 | Stop | 停止 | 停止 |
| Recycle Bin, in a menu | 휴지통으로 보내기 | Move to Recycle Bin | ごみ箱へ移動 | 移至回收站 |
| Recycle Bin, on a button | 휴지통으로 | Move to bin | ごみ箱へ | 移至回收站 |
| Show a file in its folder | 폴더에서 보기 | Show in folder | フォルダーで表示 | 在文件夹中显示 |
| Open a folder | 폴더 열기 | Open folder | フォルダーを開く | 打开文件夹 |
| More (folded lines) | 자세히 | More | 詳細 | 更多 |
| Next step | 다음 | Next | 次へ | 下一步 |
| Back step | 이전 | Back | 戻る | 上一步 |
| Save | 저장 | Save | 保存 | 保存 |
| Cancel | 취소 | Cancel | キャンセル | 取消 |
| Allow | 허용 | Allow | 許可 | 允许 |
| Decline | 거절 | Decline | 拒否 | 拒绝 |
