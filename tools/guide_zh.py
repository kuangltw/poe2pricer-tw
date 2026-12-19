"""Traditional Chinese (zh-TW) in the guide, data/guide/README.html.

The guide holds every passage once per language, as sibling elements with the class of the
language ("en", "de", "ru"). This adds a "zh" element after each English one.

    python tools/guide_zh.py extract <file.json>   the English elements, class "en" → "zh", to translate
    python tools/guide_zh.py merge <file.json>     the translated elements into the guide, after their English ones

merge replaces "zh" elements put in before, so it can run again.
"""

import html.parser
import json
import pathlib
import re
import sys

GUIDE = pathlib.Path(__file__).resolve().parent.parent / "data/guide/README.html"
VOID = {"img", "br", "hr", "meta", "link", "input", "source"}


class Elements(html.parser.HTMLParser):
    """Start and end offsets of the elements whose class has the given token."""

    def __init__(self, text, token):
        super().__init__(convert_charrefs=False)
        self.text, self.token, self.found, self.open = text, token, [], []
        self.lines = [0]
        for m in re.finditer("\n", text):
            self.lines.append(m.end())

    def position(self):
        line, column = self.getpos()
        return self.lines[line - 1] + column

    def handle_starttag(self, tag, attrs):
        if tag in VOID:
            return
        classes = (dict(attrs).get("class") or "").split()
        self.open.append((tag, self.position(), self.token in classes))

    def handle_endtag(self, tag):
        while self.open:
            name, start, wanted = self.open.pop()
            if name == tag:
                if wanted and not any(w for _, _, w in self.open):
                    end = self.text.index(">", self.position()) + 1
                    self.found.append((start, end))
                return


def elements(text, token):
    parser = Elements(text, token)
    parser.feed(text)
    return sorted(parser.found)


def with_class(element, old, new):
    return re.sub(r'class="([^"]*)"', lambda m: 'class="' + " ".join(new if c == old else c for c in m.group(1).split()) + '"', element, count=1)


def main():
    command, file = sys.argv[1], pathlib.Path(sys.argv[2])
    text = GUIDE.read_text(encoding="utf-8")
    if command == "extract":
        items = [{"i": i, "html": with_class(text[s:e], "en", "zh")} for i, (s, e) in enumerate(elements(text, "en"))]
        file.write_text(json.dumps(items, ensure_ascii=False, indent=1), encoding="utf-8")
        print(f"{len(items)} elements → {file}")
    elif command == "merge":
        items = {it["i"]: it["html"] for it in json.loads(file.read_text(encoding="utf-8"))}
        # Earlier Chinese elements go first, with the line break before them.
        for s, e in reversed(elements(text, "zh")):
            s2 = s - 1 if text[s - 1 : s] == "\n" else s
            text = text[:s2] + text[e:]
        english = elements(text, "en")
        if len(english) != len(items):
            sys.exit(f"{len(english)} English elements, {len(items)} translated")
        for i, (s, e) in reversed(list(enumerate(english))):
            text = text[:e] + "\n" + items[i] + text[e:]
        GUIDE.write_text(text, encoding="utf-8")
        print(f"{len(items)} elements merged into {GUIDE.name}")
    else:
        sys.exit(__doc__)


if __name__ == "__main__":
    main()
