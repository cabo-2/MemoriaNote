"""Drive real zsh completion through a PTY and capture terminal byte events."""

import base64
import errno
import fcntl
import hashlib
import os
from pathlib import Path
import pty
import select
import shutil
import signal
import struct
import subprocess
import tempfile
import termios
import time

import pyte

from sample_notebook import api, body_bytes, check_file, inspect_sample, isolated_environment, manifest

COLUMNS = 72
ROWS = 10
PROMPT = "lantern % "
SETUP = Path(__file__).resolve().with_name("zsh_setup.zsh")
SCENES = (
    ("01-notebook", "Notebook", "tab"),
    ("02-tags", "Tags", "tab"),
    ("03-list", "Page list", "enter"),
    ("04-filtered-pages", "Pages matching a tag", "tab"),
    ("05-page-body", "Read a page", "enter"),
)


class ZshSession:
    def __init__(self, executable, workspace, environment):
        self.executable = executable
        self.workspace = workspace
        self.environment = environment
        self.pid = None
        self.fd = None

    def __enter__(self):
        self.pid, self.fd = pty.fork()
        if self.pid == 0:
            try:
                self.set_size(0)
                os.chdir(self.workspace)
                os.execve(self.executable, [self.executable, "-f", "-i"], self.environment)
            finally:
                os._exit(127)
        try:
            self.set_size(self.fd)
        except OSError:
            self.__exit__(None, None, None)
            raise
        return self

    @staticmethod
    def set_size(fd):
        fcntl.ioctl(fd, termios.TIOCSWINSZ, struct.pack("HHHH", ROWS, COLUMNS, 0, 0))

    def __exit__(self, *_):
        if self.fd is not None:
            os.close(self.fd)
        if self.pid is not None:
            # Closing the PTY normally sends SIGHUP. Reap the child even after a failed capture.
            deadline = time.monotonic() + 2
            while time.monotonic() < deadline:
                if os.waitpid(self.pid, os.WNOHANG)[0]:
                    return
                time.sleep(0.02)
            try:
                os.killpg(self.pid, signal.SIGKILL)
            except ProcessLookupError:
                pass
            os.waitpid(self.pid, 0)

    def send(self, data):
        os.write(self.fd, data)

    def read(self, timeout):
        if not select.select([self.fd], [], [], max(0, timeout))[0]:
            return b""
        try:
            data = os.read(self.fd, 65536)
        except OSError as error:
            if error.errno == errno.EIO:
                raise RuntimeError("zsh closed its terminal unexpectedly") from error
            raise
        if not data:
            raise RuntimeError("zsh closed its terminal unexpectedly")
        return data

    def drain(self, quiet=0.06, timeout=5):
        result = bytearray()
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            data = self.read(min(quiet, deadline - time.monotonic()))
            if not data:
                return bytes(result)
            result.extend(data)
        raise RuntimeError("zsh did not become idle")

    def start(self):
        self.drain(quiet=0.1)
        self.send(b'source "$MN_DEMO_SETUP"\r')
        output = bytearray()
        deadline = time.monotonic() + 15
        while time.monotonic() < deadline:
            output.extend(self.read(0.1))
            if b"MN_DEMO_READY" in output:
                self.drain(quiet=0.1)
                return
        raise RuntimeError(f"zsh completion initialization failed: {bytes(output)!r}")


class Recorder:
    def __init__(self, shell):
        self.shell = shell
        self.events = []
        self.time_ms = 0
        self.capture_start = time.monotonic()
        self.screen = None
        self.stream = None
        self.scene = None

    def text(self):
        return "\n".join(self.screen.display)

    def collect(self, predicate, action, quiet=0.06):
        output = bytearray()
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline:
            data = self.shell.read(0.1)
            if data:
                output.extend(data)
                self.stream.feed(data)
            if predicate(self.text()):
                tail = self.shell.drain(quiet=quiet)
                output.extend(tail)
                self.stream.feed(tail)
                if predicate(self.text()):
                    break
        else:
            raise RuntimeError(f"Expected {action} output missing in {self.scene}:\n{self.text()}")
        # Save real terminal bytes, with an editorial timestamp that excludes process latency.
        self.events.append({
            "atMs": self.time_ms,
            "capturedMs": round((time.monotonic() - self.capture_start) * 1000),
            "scene": self.scene,
            "action": action,
            "data": base64.b64encode(output).decode("ascii"),
        })

    def start_scene(self, name):
        self.scene = name
        self.screen = pyte.Screen(COLUMNS, ROWS)
        self.stream = pyte.ByteStream(self.screen)
        self.shell.send(b"\x0c")  # ZLE clear-screen, from the real PTY.
        self.collect(lambda text: text.strip() == PROMPT.strip(), "scene", quiet=0.12)
        self.time_ms += 300

    def type_command(self, characters, prefix=""):
        previous_menu = visible_lines(self.text())[1:]
        for index, character in enumerate(characters):
            self.shell.send(character.encode("utf-8"))
            command = prefix + characters[:index + 1]
            self.collect(lambda text: input_line_matches(text, command, previous_menu)
                         and self.screen.cursor.x == len(PROMPT + command), "type", quiet=0.025)
            self.time_ms += 50
        self.time_ms += 200

    def complete(self, predicate, hold_ms):
        self.shell.send(b"\t")
        self.collect(predicate, "tab", quiet=0.12)
        self.time_ms += hold_ms

    def complete_unique(self, command, hold_ms):
        previous_menu = visible_lines(self.text())[1:]
        self.complete(lambda text: input_line_matches(text, command, previous_menu)
                      and self.screen.cursor.x == len(PROMPT + command) + 1, hold_ms)

    def execute(self, command, expected_output, hold_ms):
        self.shell.send(b"\r")
        self.collect(lambda text: command_result_matches(text, command, expected_output),
                     "enter", quiet=0.12)
        self.time_ms += hold_ms


def visible_lines(text):
    """Strip terminal cell padding while retaining blank lines inside command output."""
    return "\n".join(line.rstrip() for line in text.splitlines()).rstrip("\n").splitlines()


def input_line_matches(text, command, previous_menu):
    lines = visible_lines(text)
    return (bool(lines) and lines[0] == PROMPT + command.rstrip()
            and lines[1:] in ([], previous_menu))


def command_result_matches(text, command, expected_output):
    expected = PROMPT + command.rstrip() + "\n" + expected_output + PROMPT.rstrip()
    return visible_lines(text) == visible_lines(expected)


def completion_list_matches(text, command, heading, candidates):
    """Require the expected real menu, without additional visible shell output."""
    lines = text.rstrip().splitlines()
    if len(lines) < 3 or lines[0].rstrip() != PROMPT + command.rstrip() or lines[1].strip() != heading:
        return False
    remaining = " ".join(" ".join(lines[2:]).split())
    for candidate in candidates:
        if candidate not in remaining:
            return False
        remaining = remaining.replace(candidate, "", 1)
    return not remaining.strip()


def capture(executable, sample):
    check_file(sample)
    original = sample.read_bytes()
    zsh = shutil.which("zsh")
    if zsh is None:
        raise RuntimeError("zsh 5.9 or later is required")
    version = subprocess.check_output([zsh, "--version"], text=True).split()[1]
    if tuple(map(int, version.split(".")[:2])) < (5, 9):
        raise RuntimeError("zsh 5.9 or later is required")

    with tempfile.TemporaryDirectory(prefix="mn-readme-") as directory:
        root = Path(directory)
        workspace = root / "workspace"
        workspace.mkdir()
        local_sample = workspace / manifest()["notebook"]
        local_sample.write_bytes(original)
        environment = isolated_environment(root / "state")
        ids = inspect_sample(executable, local_sample, environment)
        if local_sample.read_bytes() != original:
            raise ValueError("Sample validation changed the temporary notebook")
        functions = root / "functions"
        functions.mkdir()
        binary = root / "bin"
        binary.mkdir()
        (binary / "mn").symlink_to(executable)
        environment.pop("FPATH", None)
        environment.update({
            "PATH": os.pathsep.join((str(binary), "/usr/bin", "/bin")),
            "TERM": "xterm-256color", "LC_ALL": "C.UTF-8", "LANG": "C.UTF-8",
            "MN_DEMO_FUNCTIONS": str(functions), "MN_DEMO_SETUP": str(SETUP),
        })
        # Use the same target executable for the adapter and its dynamic provider.
        adapter = subprocess.run([str(executable), "completion", "zsh"], cwd=workspace,
                                 env=environment, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                 check=True, timeout=30).stdout
        (functions / "_mn").write_bytes(adapter)

        pages = manifest()["pages"]
        tags = sorted({tag for page in pages for tag in page["tags"]})
        release_pages = sorted(page["name"] for page in pages if "release" in page["tags"])
        filtered_pages = [f"{name} -- {ids[name][:8]}" for name in release_pages]
        checklist = next(page for page in pages if page["name"] == "release-checklist")
        with ZshSession(zsh, workspace, environment) as shell:
            shell.start()
            recorder = Recorder(shell)

            recorder.start_scene("01-notebook")
            recorder.type_command("mn use pro")
            recorder.complete(lambda text: input_line_matches(text, "mn use project-lantern.mnote", []), 1100)
            recorder.execute("mn use project-lantern.mnote", 'Selected notebook "project-lantern.mnote".\n', 1000)
            status = api(executable, workspace, environment, "workspace.status")
            if (status["status"] != "ready"
                    or (status["selection"] or {}).get("name") != local_sample.name):
                raise RuntimeError(f"Notebook selection did not succeed: {status}")

            recorder.start_scene("02-tags")
            recorder.type_command("mn ls --tag ")
            recorder.complete(lambda text: completion_list_matches(text, "mn ls --tag", "tags", tags), 2000)
            recorder.scene = "03-list"
            recorder.type_command("rel", prefix="mn ls --tag ")
            recorder.complete_unique("mn ls --tag release", 450)
            recorder.execute("mn ls --tag release", "\n".join(release_pages) + "\n", 2100)

            recorder.start_scene("04-filtered-pages")
            recorder.type_command("mn cat --tag release ")
            # zsh inserts the shared release- prefix and lists both matching pages.
            recorder.complete(lambda text: completion_list_matches(
                text, "mn cat --tag release release-", "pages", filtered_pages), 2000)
            recorder.scene = "05-page-body"
            recorder.type_command("c", prefix="mn cat --tag release release-")
            recorder.complete_unique("mn cat --tag release release-checklist", 450)
            recorder.execute("mn cat --tag release release-checklist", body_bytes(checklist).decode("utf-8"), 3800)

            # Return to the original real prompt for a calm loop boundary.
            recorder.start_scene("01-notebook")
            recorder.time_ms += 1000
        if local_sample.read_bytes() != original:
            raise ValueError("Recording modified the temporary sample")
        check_file(local_sample)
    if sample.read_bytes() != original:
        raise ValueError("Source sample changed during recording")
    check_file(sample)
    return {
        "format": "memorianote.readme-terminal.v1",
        "columns": COLUMNS,
        "rows": ROWS,
        "sampleSha256": hashlib.sha256(original).hexdigest(),
        "durationMs": recorder.time_ms,
        "events": recorder.events,
    }
