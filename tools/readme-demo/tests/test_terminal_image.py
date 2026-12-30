"""Exercise the pinned terminal model with a small ANSI fixture."""

import importlib.util
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

HAS_RENDERER = (sys.platform.startswith("linux") and importlib.util.find_spec("pyte") is not None
                and importlib.util.find_spec("PIL") is not None)


@unittest.skipUnless(HAS_RENDERER, "Optional Linux rendering dependencies are required")
class TerminalImageTests(unittest.TestCase):
    def test_menu_requires_only_expected_candidates(self):
        from record_terminal import completion_list_matches

        menu = "lantern % mn ls --tag re   \ntags  \nrelease  review  \n     "
        self.assertTrue(completion_list_matches(menu, "mn ls --tag re", "tags", ("release", "review")))
        self.assertFalse(completion_list_matches(menu + "unexpected", "mn ls --tag re", "tags",
                                                 ("release", "review")))

    def test_input_accepts_a_retained_menu_but_rejects_other_output(self):
        from record_terminal import input_line_matches

        menu = ["tags", "release  review"]
        self.assertTrue(input_line_matches("lantern % mn ls --tag rel   \ntags\nrelease  review  ",
                                              "mn ls --tag rel", menu))
        self.assertFalse(input_line_matches("lantern % mn ls --tag rel\nunexpected",
                                               "mn ls --tag rel", menu))

    def test_command_result_requires_body_and_returned_prompt(self):
        from record_terminal import command_result_matches

        command = "mn cat --tag release release-checklist"
        body = "# Release checklist\n\n- [ ] Confirm the backup is readable.\n"
        output = f"lantern % {command}    \n# Release checklist   \n   \n- [ ] Confirm the backup is readable.   \nlantern %  \n   "
        self.assertTrue(command_result_matches(output, command, body))
        self.assertFalse(command_result_matches(output.replace("lantern %  \n", ""), command, body))
        self.assertFalse(command_result_matches(output.replace("readable", "verified"), command, body))

    def test_terminal_state_and_color_rendering(self):
        import pyte
        from terminal_image import COLUMNS, ROWS, WIDTH, HEIGHT, TerminalImage, terminal_color

        screen = pyte.Screen(COLUMNS, ROWS)
        stream = pyte.ByteStream(screen)
        stream.feed("A界B".encode("utf-8"))
        self.assertEqual(screen.buffer[0][1].data, "界")
        self.assertEqual(screen.buffer[0][2].data, "")
        self.assertEqual(screen.buffer[0][3].data, "B")
        stream.feed(b"\r\x1b[2K\x1b[38;5;45mRe\x1b[0m\x1b[2;1H\x1b[7mOK\x1b[0m")
        self.assertTrue(screen.display[0].startswith("Re"))
        self.assertEqual(terminal_color(screen.buffer[0][0].fg, "#FFFFFF"), "#00d7ff")
        self.assertTrue(screen.buffer[1][0].reverse)
        image = TerminalImage().render(screen, "01-notebook")
        self.assertEqual(image.size, (WIDTH, HEIGHT))
        stream.feed(b"\x1b[2J\x1b[H")
        self.assertTrue(all(not line.strip() for line in screen.display))
        self.assertEqual((screen.cursor.x, screen.cursor.y), (0, 0))


if __name__ == "__main__":
    unittest.main()
