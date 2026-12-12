"""Live cards over the real board MCP: a Bloom built from this checkout, a scratch data folder, JSON-RPC through the relay.

  python -I tools/board_ui_mcp_check.py [<Bloom.exe>]       default src/Bloom/bin/Debug/net10.0-windows/Bloom.exe

Makes a new folder under %TEMP% with a settings file (so no first-run window) and one empty board, starts Bloom on it
with --no-hook --no-tray --qa-measure (no window, notice cards off the screen, quits by itself), and talks to the board
MCP the way an agent does: `Bloom.exe --board-mcp <pipe>` on stdin/stdout. It places the board_ui_catalog example,
reads it back with board_read, sends a bad message, changes the data model, asks board_ui_events, tries the board AI's
chat target from outside, and deletes the surface. Each step prints one line; the exit code is the number of failed
steps. The undo click and a pressed button are the user's side of the board and are covered by the unit tests
(BoardAppTests.LiveCard*, AnExternalCardsAction*). The scratch folder is removed at the end (--keep leaves it).
"""
import ctypes
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DEFAULT_EXE = os.path.join(ROOT, "src", "Bloom", "bin", "Debug", "net10.0-windows", "Bloom.exe")
RUN_SECONDS = 90  # --qa-measure: Bloom quits by itself after this, whatever happens to this script
PIPE_WAIT = 60
BOARD_ID = "ui-check-board"

failures = 0


def step(name, ok, detail=""):
    global failures
    if not ok:
        failures += 1
    print(f"{'ok  ' if ok else 'FAIL'} {name}{': ' + detail if detail else ''}", flush=True)


def pipe_name(data_dir):
    """Paths.Pipe("board-mcp") of a Bloom started with --data <data_dir>."""
    digest = hashlib.sha256(os.path.abspath(data_dir).lower().encode("utf-8")).hexdigest().upper()[:10]
    session = ctypes.c_ulong()
    ctypes.windll.kernel32.ProcessIdToSessionId(os.getpid(), ctypes.byref(session))
    sid = subprocess.run(["whoami", "/user", "/fo", "csv", "/nh"], capture_output=True, text=True, check=True).stdout.strip().split(",")[-1].strip('"')
    return f"Bloom.Dev.{digest}.board-mcp.{session.value}.{sid}"


def make_scratch():
    data = tempfile.mkdtemp(prefix="bloom-ui-check-")
    with open(os.path.join(data, "settings.json"), "w", encoding="utf-8") as f:
        f.write("{}")
    board = os.path.join(data, "local", "boards", BOARD_ID)
    os.makedirs(board)
    now = int(time.time() * 1000)
    doc = {"version": 1, "meta": {"id": BOARD_ID, "title": "Live card check", "createdAt": now, "updatedAt": now}, "items": [], "frames": []}
    with open(os.path.join(board, "board.json"), "w", encoding="utf-8") as f:
        json.dump(doc, f)
    return data


class Relay:
    """One `Bloom.exe --board-mcp <pipe>`: JSON-RPC requests, one line each way."""

    def __init__(self, exe, pipe):
        self.proc = subprocess.Popen([exe, "--board-mcp", pipe], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        self.next_id = 0

    def request(self, method, params=None):
        self.next_id += 1
        message = {"jsonrpc": "2.0", "id": self.next_id, "method": method}
        if params is not None:
            message["params"] = params
        self.proc.stdin.write((json.dumps(message, ensure_ascii=False) + "\n").encode("utf-8"))
        self.proc.stdin.flush()
        line = self.proc.stdout.readline()
        if not line:
            raise RuntimeError("the relay closed: " + self.proc.stderr.read().decode("utf-8", "replace"))
        return json.loads(line)

    def call(self, tool, arguments):
        """(isError, the tool's JSON answer)."""
        result = self.request("tools/call", {"name": tool, "arguments": arguments})["result"]
        text = result["content"][0]["text"]
        try:
            payload = json.loads(text)
        except ValueError:
            payload = text
        return bool(result.get("isError")), payload

    def close(self):
        self.proc.stdin.close()
        self.proc.wait(10)


def live_ui_items(relay):
    _, read = relay.call("board_read", {"boardId": BOARD_ID})
    return [i for i in read.get("items", []) if i.get("kind") == "ui"]


def run(relay):
    relay.request("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "board-ui-check", "version": "1"}})
    tools = [t["name"] for t in relay.request("tools/list")["result"]["tools"]]
    step("tools/list has the live-card tools", all(t in tools for t in ("board_ui", "board_ui_catalog", "board_ui_events")), ", ".join(tools))

    err, catalog = relay.call("board_ui_catalog", {})
    ids = [c.get("catalogId") for c in catalog.get("catalogs", [])] if not err else []
    step("board_ui_catalog", not err and len(ids) == 2, ", ".join(map(str, ids)))
    example = catalog["example"]

    err, made = relay.call("board_ui", {"boardId": BOARD_ID, "title": "촬영 준비", "messages": example})
    surfaces = made.get("surfaces", []) if isinstance(made, dict) else []
    step("board_ui places the example checklist", not err and len(surfaces) == 1 and surfaces[0].get("where") == "board", json.dumps(surfaces, ensure_ascii=False))
    item_id = surfaces[0].get("itemId") if surfaces else None

    cards = live_ui_items(relay)
    card = cards[0] if cards else {}
    done = (card.get("data") or {}).get("tasks", [{}, {}])[1].get("done")
    step("board_read shows it", len(cards) == 1 and card.get("id") == item_id and card.get("surfaceId") == "shoot-checklist",
         f"kind={card.get('kind')} surfaceId={card.get('surfaceId')} title={card.get('title')} tasks[1].done={done}")

    bad = [{"version": "1.0", "updateDataModel": {"surfaceId": "shoot-checklist", "path": "/note", "value": "x"}},
           {"version": "1.0", "updateComponents": {"surfaceId": "shoot-checklist", "components": [{"id": "root", "component": "Marquee"}]}}]
    err, refused = relay.call("board_ui", {"boardId": BOARD_ID, "messages": bad})
    error = (refused.get("errors") or [{}])[0].get("error", {}) if isinstance(refused, dict) else {}
    step("a bad message is refused with its path", err and error.get("code") == "VALIDATION_FAILED", f"{error.get('code')} {error.get('path')}")
    after = live_ui_items(relay)
    step("and nothing of that call changed", len(after) == 1 and (after[0].get("data") or {}).get("note") == "", f"note={(after[0].get('data') or {}).get('note')!r}" if after else "card gone")

    update = [{"version": "1.0", "updateDataModel": {"surfaceId": "shoot-checklist", "path": "/note", "value": "조명 확인"}}]
    err, changed = relay.call("board_ui", {"boardId": BOARD_ID, "messages": update})
    note = (live_ui_items(relay)[0].get("data") or {}).get("note")
    step("updateDataModel changes the data", not err and note == "조명 확인", f"note={note!r}")

    started = time.monotonic()
    err, events = relay.call("board_ui_events", {"boardId": BOARD_ID, "waitSeconds": 0})
    step("board_ui_events with nothing pressed", not err and events.get("messages") == [] and events.get("boardOpen") is True,
         f"{len(events.get('messages', []))} messages, boardOpen={events.get('boardOpen')}, {time.monotonic() - started:.1f} s")

    err, chat = relay.call("board_ui", {"boardId": BOARD_ID, "target": "chat", "messages": update})
    step("target chat from outside is refused", err, str(chat)[:140])

    gone = [{"version": "1.0", "deleteSurface": {"surfaceId": "shoot-checklist"}}]
    err, deleted = relay.call("board_ui", {"boardId": BOARD_ID, "messages": gone})
    step("deleteSurface takes the card away", not err and live_ui_items(relay) == [], json.dumps(deleted.get("surfaces") if isinstance(deleted, dict) else deleted, ensure_ascii=False))


def main():
    exe = os.path.abspath(sys.argv[1]) if len(sys.argv) > 1 and not sys.argv[1].startswith("--") else DEFAULT_EXE
    keep = "--keep" in sys.argv
    data = make_scratch()
    pipe = pipe_name(data)
    print(f"Bloom {exe}\ndata  {data}\npipe  {pipe.split('.board-mcp.')[0]}.board-mcp", flush=True)
    bloom = subprocess.Popen([exe, "--data", data, "--no-hook", "--no-tray", "--qa-measure", str(RUN_SECONDS)])
    try:
        deadline = time.monotonic() + PIPE_WAIT
        while pipe not in os.listdir("\\\\.\\pipe\\"):
            if time.monotonic() > deadline or bloom.poll() is not None:
                step("the board MCP pipe opened", False, f"Bloom exit {bloom.poll()}")
                return
            time.sleep(0.5)
        relay = Relay(exe, pipe)
        try:
            run(relay)
        finally:
            relay.close()
    finally:
        try:
            bloom.wait(RUN_SECONDS + 30)
        except subprocess.TimeoutExpired:
            bloom.kill()
            bloom.wait()
        if not keep:
            shutil.rmtree(data, ignore_errors=True)
    print(f"{failures} failed", flush=True)


if __name__ == "__main__":
    main()
    sys.exit(failures)
