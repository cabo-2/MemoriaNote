"""Replay terminal output with pyte, then encode a fixed-theme GIF with Pillow."""

import base64
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont
import pyte

from record_terminal import COLUMNS, ROWS, SCENES

INK = "#18212F"
PAPER = "#F4F6F3"
TEAL = "#2CB7A3"
FRAME_BACKGROUND = "#101721"
HEADER = "#253141"
MUTED = "#A8B6C4"
COLORS = {
    "black": "#101721", "red": "#E77D87", "green": "#7DD2B1", "brown": "#E6BD7A",
    "blue": "#8DB9F0", "magenta": "#C9A6E8", "cyan": TEAL, "white": PAPER,
    "brightblack": "#8290A1", "brightred": "#FFA2A8", "brightgreen": "#9BE7C9",
    "brightbrown": "#FFDC9F", "brightblue": "#B3D2FF", "brightmagenta": "#E4C9FF",
    "brightcyan": "#78E0CC", "brightwhite": "#FFFFFF",
    # pyte 0.8.2 uses this spelling for the bright magenta background.
    "bfightmagenta": "#E4C9FF",
}
FONT_DIR = Path(__file__).resolve().with_name("fonts")
FONT_SIZE = 19
CELL_WIDTH = 12
LINE_HEIGHT = 26
PADDING = 22
HEADER_HEIGHT = 52
WIDTH = COLUMNS * CELL_WIDTH + 2 * PADDING
HEIGHT = ROWS * LINE_HEIGHT + HEADER_HEIGHT + 2 * PADDING
SCENE_LABELS = {name: title for name, title, _ in SCENES}
SCREENSHOT_ACTIONS = {name: action for name, _, action in SCENES}


def terminal_color(name, default):
    if name == "default":
        return default
    if name in COLORS:
        return COLORS[name]
    # pyte stores 256-color and true-color SGR values as six hexadecimal digits.
    if len(name) == 6:
        int(name, 16)
        return "#" + name
    raise ValueError(f"Unknown terminal color: {name}")


class TerminalImage:
    def __init__(self):
        self.regular = ImageFont.truetype(str(FONT_DIR / "SourceCodePro-Regular.otf"), FONT_SIZE)
        self.bold = ImageFont.truetype(str(FONT_DIR / "SourceCodePro-Bold.otf"), FONT_SIZE)
        self.caption = ImageFont.truetype(str(FONT_DIR / "SourceCodePro-Regular.otf"), 16)
        self.title = ImageFont.truetype(str(FONT_DIR / "SourceCodePro-Bold.otf"), 17)

    def render(self, screen, scene, key=None):
        image = Image.new("RGB", (WIDTH, HEIGHT), FRAME_BACKGROUND)
        draw = ImageDraw.Draw(image)
        draw.rectangle((0, 0, WIDTH, HEADER_HEIGHT - 1), fill=HEADER)
        draw.rectangle((0, HEADER_HEIGHT - 2, WIDTH, HEADER_HEIGHT - 1), fill=TEAL)
        draw.text((PADDING, 15), "Memoria Note · zsh", font=self.title, fill=PAPER)
        label = SCENE_LABELS[scene]
        right = WIDTH - PADDING - (88 if key else 0)
        draw.text((right, 15), label, font=self.caption, fill=MUTED, anchor="ra")
        if key:
            draw.rounded_rectangle((WIDTH - 94, 11, WIDTH - PADDING, 40), radius=5,
                                   fill=INK, outline=TEAL, width=1)
            draw.text((WIDTH - 58, 25), key, font=self.caption, fill=TEAL, anchor="mm")
        top = HEADER_HEIGHT + PADDING
        for row in range(ROWS):
            line = screen.buffer[row]
            y = top + row * LINE_HEIGHT
            # Paint backgrounds separately so the stub cell of a double-width character
            # cannot overwrite its glyph. pyte owns cursor movement and display widths.
            for column in range(COLUMNS):
                char = line[column]
                fg = terminal_color(char.fg, PAPER)
                bg = terminal_color(char.bg, FRAME_BACKGROUND)
                if char.reverse:
                    bg = fg
                if bg != FRAME_BACKGROUND:
                    x = PADDING + column * CELL_WIDTH
                    draw.rectangle((x, y, x + CELL_WIDTH - 1, y + LINE_HEIGHT - 1), fill=bg)
            for column in range(COLUMNS):
                char = line[column]
                fg = terminal_color(char.fg, PAPER)
                if char.reverse:
                    fg = terminal_color(char.bg, FRAME_BACKGROUND)
                x = PADDING + column * CELL_WIDTH
                if char.data.strip():
                    font = self.bold if char.bold else self.regular
                    draw.text((x, y), char.data, font=font, fill=fg)
                if char.underscore:
                    draw.line((x, y + LINE_HEIGHT - 2, x + CELL_WIDTH - 1, y + LINE_HEIGHT - 2), fill=fg)
                if char.strikethrough:
                    draw.line((x, y + LINE_HEIGHT // 2, x + CELL_WIDTH - 1, y + LINE_HEIGHT // 2), fill=fg)
        if not screen.cursor.hidden and screen.cursor.x < COLUMNS:
            x = PADDING + screen.cursor.x * CELL_WIDTH
            y = top + screen.cursor.y * LINE_HEIGHT
            # A steady underline cursor avoids blink and preserves the character above it.
            draw.rectangle((x, y + LINE_HEIGHT - 3, x + CELL_WIDTH - 2, y + LINE_HEIGHT - 1), fill=TEAL)
        return image


def replay(recording):
    if (recording.get("format") != "memorianote.readme-terminal.v1"
            or recording["columns"] != COLUMNS or recording["rows"] != ROWS):
        raise ValueError("Unexpected terminal recording format or geometry")
    renderer = TerminalImage()
    frames = []
    screenshots = {}
    events = recording["events"]
    screen = stream = None
    for index, event in enumerate(events):
        if event["action"] == "scene":
            screen = pyte.Screen(COLUMNS, ROWS)
            stream = pyte.ByteStream(screen)
        if stream is None:
            raise ValueError("Recording must start with a scene")
        stream.feed(base64.b64decode(event["data"], validate=True))
        key = {"tab": "Tab", "enter": "Enter"}.get(event["action"])
        frame = renderer.render(screen, event["scene"], key)
        next_ms = events[index + 1]["atMs"] if index + 1 < len(events) else recording["durationMs"]
        delay = next_ms - event["atMs"]
        if delay <= 0 or delay % 10:
            raise ValueError("Frame durations must be positive multiples of 10 ms")
        if event["action"] == SCREENSHOT_ACTIONS[event["scene"]]:
            screenshots[event["scene"]] = frame
        if key:
            # Keep the key hint visible briefly, then leave the terminal result on screen.
            hint_ms = min(800, delay)
            frames.append((frame, hint_ms))
            if delay > hint_ms:
                frames.append((renderer.render(screen, event["scene"]), delay - hint_ms))
        else:
            frames.append((frame, delay))
    if set(screenshots) != set(SCENE_LABELS):
        raise ValueError("Recording does not contain all five demo scenes")
    return frames, screenshots


def write_gif(frames, screenshots, output):
    # Build one reproducible shared palette from the five completed scene images.
    palette_source = Image.new("RGB", (WIDTH, HEIGHT * len(screenshots)))
    for index, frame in enumerate(screenshots.values()):
        palette_source.paste(frame, (0, HEIGHT * index))
    palette = palette_source.quantize(colors=256, method=Image.Quantize.MEDIANCUT)
    indexed = [frame.quantize(palette=palette, dither=Image.Dither.NONE) for frame, _ in frames]
    durations = [delay for _, delay in frames]
    indexed[0].save(output, format="GIF", save_all=True, append_images=indexed[1:],
                    duration=durations, loop=0, disposal=1, optimize=True)


def verify_animation(path, expected_duration):
    """Check the fully encoded preview before publishing it."""
    with Image.open(path) as image:
        if image.size != (WIDTH, HEIGHT) or image.n_frames < 2 or image.info.get("loop") != 0:
            raise ValueError("Unexpected GIF geometry, frame count, or loop setting")
        duration = 0
        for index in range(image.n_frames):
            image.seek(index)
            duration += image.info.get("duration", 0)
            image.load()
        if duration != expected_duration or not 12000 <= duration <= 20000:
            raise ValueError(f"Unexpected GIF playback duration: {duration} ms")
