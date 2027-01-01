#!/bin/sh
# Makes every picture of one release's update log: sh tools/whatsnew/make.sh <version>
# Scenes with words are made once per language (<name>-<lang>.webp), the others once.
set -e
here=$(dirname "$0")
out="$here/../../docs/media/whatsnew/$1"
[ -n "$1" ] || { echo "usage: make.sh <version>"; exit 2; }
case "$1" in
1.0.0)
  node "$here/capture.mjs" taskbar "$out/taskbar.webp"
  node "$here/capture.mjs" alttab "$out/alttab.webp"
  for lang in ko en; do
    node "$here/capture.mjs" memory "$out/memory-$lang.webp" --lang $lang
    node "$here/capture.mjs" brightness "$out/brightness-$lang.webp" --lang $lang
    node "$here/capture.mjs" coffee "$out/coffee-$lang.webp" --lang $lang
  done ;;
1.1.0)
  for lang in ko en; do
    node "$here/capture.mjs" snippets "$out/snippets-$lang.webp" --lang $lang
  done ;;
1.2.0)
  for lang in ko en; do
    node "$here/capture.mjs" reorder "$out/reorder-$lang.webp" --lang $lang
  done ;;
1.3.0)
  for lang in ko en; do
    node "$here/capture.mjs" question "$out/question-$lang.webp" --lang $lang
  done ;;
1.4.0)
  for lang in ko en; do
    node "$here/capture.mjs" chat "$out/chat-$lang.webp" --lang $lang
  done ;;
1.4.3)
  for lang in ko en; do
    node "$here/capture.mjs" auto "$out/auto-$lang.webp" --lang $lang
  done ;;
1.5.0|1.5.1)
  for lang in ko en; do
    node "$here/capture.mjs" runcard "$out/runcard-$lang.webp" --lang $lang
  done ;;
1.6.0)
  # the first-run guide's own pages: take them first (pages.py says how), one folder per language under $TUTORIAL_SHOTS
  for lang in ko en; do
    python "$here/pages.py" "$TUTORIAL_SHOTS/$lang" "$out/tutorial-$lang.webp" --lang $lang
  done ;;
1.6.1)
  # the capture drawing bar's own frames: take them first, one capture folder for both languages in $DRAW_FRAMES:
  #   Bloom.exe --data <empty folder> --no-hook --no-tray --demo --lang <lang> --capture $DRAW_FRAMES --qa-set drawclip
  for lang in ko en; do
    python "$here/pack.py" "$DRAW_FRAMES/drawclip-$lang" "$out/draw-$lang.webp"
  done ;;
1.7.0)
  # the taskbar page's monitor map: take its frames first, one capture folder for both languages in $EDGE_FRAMES:
  #   Bloom.exe --data <empty folder> --no-hook --no-tray --demo --lang <lang> --capture $EDGE_FRAMES --qa-set edgeclip
  for lang in ko en; do
    python "$here/pack.py" "$EDGE_FRAMES/edgeclip-$lang" "$out/edge-$lang.webp"
  done ;;
1.8.0)
  # search: a site icon, a bookmark, the Alt digits; take the frames first, one capture folder for both languages in $FIND_FRAMES:
  #   Bloom.exe --data <empty folder> --no-hook --no-tray --demo --lang <lang> --capture $FIND_FRAMES --qa-set findclip
  for lang in ko en; do
    python "$here/pack.py" "$FIND_FRAMES/findclip-$lang" "$out/find-$lang.webp"
  done ;;
1.8.4|1.8.5)
  for lang in ko en; do
    node "$here/capture.mjs" lighter "$out/lighter-$lang.webp" --lang $lang
  done ;;
1.8.6)
  # bookmark rows and a Google Lens page, before and after: cut the pieces in assets/browser from QA captures first
  # (browser_pieces.py says how)
  for lang in ko en; do
    node "$here/capture.mjs" browser "$out/browser-$lang.webp" --lang $lang
  done ;;
1.9.0)
  # the Style line and the launcher, Default then Dew: cut the pieces in assets/dew from the styles QA set first
  # (dew_pieces.py says how)
  for lang in ko en; do
    node "$here/capture.mjs" dew "$out/dew-$lang.webp" --lang $lang
  done ;;
1.13.0)
  # Live Translation over a page, before and after: take the pictures first with a dev build over a page on the screen,
  #   Bloom.exe --data <folder whose settings.json has ocrLanguage zh and translateTo ko or en> --no-hook --no-tray \
  #     --qa-live <x,y,w,h> <out dir>   (its screen.png), and the area as it was in $LIVE_BEFORE
  for lang in ko en; do
    python "$here/fade.py" "$LIVE_BEFORE" "$LIVE_SHOTS/$lang/screen.png" "$out/translate-$lang.webp" --border FF3B3B
  done ;;
1.14.0)
  # Google Lens over three blocks of the OCR sample sheet (Japanese, Chinese, Thai), before and after: run a dev build
  #   Bloom.exe --data <scratch> --no-hook --no-tray --lang ko|en --qa-lens <dir> <three.png>   (its lens-three.png),
  #   and the same picture with the area's original pixels pasted 24 px in as $LENS_SHOTS/$lang/before.png
  for lang in ko en; do
    python "$here/fade.py" "$LENS_SHOTS/$lang/before.png" "$LENS_SHOTS/$lang/lens-three.png" "$out/lens-$lang.webp"
  done ;;
1.15.0)
  # the colour picker and palettes: take the QA sets first, with a new empty data folder for each run,
  #   Bloom.exe --data <empty folder> --no-hook --no-tray --demo --lang <lang> --capture $COLOR_SHOTS --qa-set palette
  #   (one folder for both languages)
  for lang in ko en; do
    p="$COLOR_SHOTS/$lang-dark-1100x700"
    python "$here/slides.py" "$out/pick-$lang.webp" "$COLOR_SHOTS/$lang-p11-pick-lens.png" "$p-p12-picked-palette.png" --size 1100x700
    python "$here/slides.py" "$out/view-$lang.webp" "$p-p07-color-view.png" "$p-p13-previous-contrast.png"
    python "$here/slides.py" "$out/order-$lang.webp" "$p-p14-share.png" "$p-p14-smooth.png" "$p-p14-light.png" "$p-p14-hue.png"
  done ;;
1.16.0)
  # the board AI's live card, half written and then on the board: the readme set's R-board-draft and R-board, one
  # folder per language in $BOARD_SHOTS/<lang>, each run with a new data folder whose settings.json is {"accent":"gray"},
  #   Bloom.exe --data <that folder> --no-hook --no-tray --demo --lang <lang> --qa-scale 2 --capture $BOARD_SHOTS/<lang> --qa-set readme
  for lang in ko en; do
    python "$here/slides.py" "$out/board-$lang.webp" "$BOARD_SHOTS/$lang/R-board-draft.png" "$BOARD_SHOTS/$lang/R-board.png" --size 1100x705
  done ;;
1.16.1)
  # the same board shared: a guest's laser and a join request, then a guest's message opening the chat. The readme set's
  # R-board-share and R-board-chat, made as for 1.16.0 with {"accent":"gray","noticeSound":"off"} in settings.json
  for lang in ko en; do
    python "$here/slides.py" "$out/share-$lang.webp" "$BOARD_SHOTS/$lang/R-board-share.png" "$BOARD_SHOTS/$lang/R-board-chat.png" --size 1100x705
  done ;;
1.17.0)
  for lang in ko en; do
    node "$here/capture.mjs" pin "$out/pin-$lang.webp" --lang $lang
  done ;;
1.18.0)
  # a new T3 chat, then the same with its model menu open: the t3chat QA set first, one folder for both languages in
  # $T3_SHOTS, each run with a new data folder whose settings.json is {"noticeSound":"off"},
  #   Bloom.exe --data <that folder> --no-hook --no-tray --demo --lang <lang> --capture $T3_SHOTS --qa-set t3chat
  for lang in ko en; do
    python "$here/popup.py" "$T3_SHOTS/$lang-dark-t3-9-selected.png" "$T3_SHOTS/$lang-dark-t3-8-codex.png" "$T3_SHOTS/$lang-menu.png" 226 466
    python "$here/slides.py" "$out/picker-$lang.webp" "$T3_SHOTS/$lang-dark-t3-9-selected.png" "$T3_SHOTS/$lang-menu.png"
  done ;;
2.0.0)
  # the taskbar, and eleven scenes of the app itself: take their frames first, each with a new data folder, on a quiet desktop,
  #   BLOOM_QA_GLASS_BACK=tools/whatsnew/assets/desktop/quiet.jpg (petals.jpg for clip-look, whose windows get clearer) \
  #     Bloom.exe --data <empty folder> --no-hook --no-tray --demo --lang <lang> --capture $CLIPS --qa-set clip-<scene>
  for lang in ko en; do
    node "$here/capture.mjs" standalone "$out/taskbar-$lang.webp" --lang $lang --quality 88
    for scene in home homes side look chat search system usage board lens player; do
      python "$here/pack.py" "$CLIPS/$scene-$lang" "$out/$scene-$lang.webp" --width 1184
    done
  done ;;
*) echo "no pictures listed for $1"; exit 2 ;;
esac
