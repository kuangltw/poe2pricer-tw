"""Traditional Chinese (zh-TW) names of the island rumours, the islands and the Expedition
runes, from poe2db.tw (流亡2編年史; content under CC BY-NC-SA 3.0, game texts by Grinding Gear
Games), for a program window set to 繁中 (display only).

One page per island (named as in RumourTexts.cs: "Castaway" → /tw/Castaway, which holds the
island's Chinese name and its "島嶼傳言") and one per rune (data/runes/runes.json: "Fire Rune"
→ /tw/Fire_Rune, its Chinese name and effect lines in braces). One request a second.
Writes data/names/zh-TW-expedition.json and prints what it could not find.

    python tools/zh_tw_poe2db.py
"""

import html
import json
import pathlib
import re
import time
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parent.parent
BASE = "https://poe2db.tw/tw/"


def page(name):
    request = urllib.request.Request(BASE + name.replace(" ", "_"), headers={"User-Agent": "Mozilla/5.0"})
    time.sleep(1)
    with urllib.request.urlopen(request, timeout=60) as response:
        text = response.read().decode("utf-8")
    text = re.sub(r"<script.*?</script>|<style.*?</style>", "", text, flags=re.S)
    lines = [html.unescape(l).strip() for l in re.sub(r"<[^>]+>", "\n", text).splitlines()]
    return [l for l in lines if l]


def cards_of(lines):
    """The item cards of a page: after a line ending in ">", lines in braces such as
    "{火焰符文}", "{", "{", "{怪物獲得：}}}", "{", "護甲", "}", "{增加暈眩門檻}" — a line split by
    links ("{", "護甲", "}") is joined again. Each card: its segments, the name first."""
    cards = []
    for i, l in enumerate(lines):
        if not l.endswith(">") or i + 1 >= len(lines) or not lines[i + 1].startswith("{"):
            continue
        text, depth = "", 0
        for part in lines[i + 1 :]:
            if depth == 0 and not part.startswith("{"):
                break
            depth += part.count("{") - part.count("}")
            text += part
        cards.append([s.strip() for s in re.split(r"[{}]+", text) if s.strip()])
    return cards


def rumours():
    # RumourTexts.All: new("All that glitters...", "Castaway"),
    source = (ROOT / "src/Poe2Pricer.Core/RumourTexts.cs").read_text(encoding="utf-8")
    block = source[source.index("All =") : source.index("];")]
    return re.findall(r'new\("((?:[^"\\]|\\.)*)", "([^"]+)"\)', block)


def main():
    islands, texts, runes, missing = {}, {}, {}, []

    for english_text, island in rumours():
        try:
            lines = page(island)
        except Exception as e:  # noqa: BLE001 - reported, the rest goes on
            missing.append(f"island {island}: {e}")
            continue
        # "Id:" follows the Chinese name twice; "島嶼傳言:" is followed by the rumour.
        name = next((lines[i - 1] for i, l in enumerate(lines) if l == "Id:"), None)
        clue = next((lines[i + 1] for i, l in enumerate(lines) if l.startswith("島嶼傳言")), None)
        if name:
            islands[island] = name
        else:
            missing.append(f"island name {island}")
        if clue:
            texts[english_text.replace('\\"', '"')] = clue
        else:
            missing.append(f"rumour {english_text}")

    data = json.loads((ROOT / "data/runes/runes.json").read_text(encoding="utf-8"))
    for rune in data["runes"]:
        english = rune["name"]["en"]
        try:
            lines = page(english)
        except Exception as e:  # noqa: BLE001
            missing.append(f"rune {english}: {e}")
            continue
        want = len(rune["effect"]["en"])
        cards = [c for c in cards_of(lines) if c]
        # A page may hold more than one card (Stone Rune is also a socketable rune): the
        # Expedition one has as many effect lines as the English text.
        card = next((c for c in cards if len(c) - 1 == want), None)
        if card is None:
            # No card that fits (Volcanic Rune has none): the name only, from the page's
            # heading above "符形組合"; the effect stays English.
            name = next((lines[i - 1] for i, l in enumerate(lines) if l.startswith("符形組合") and lines[i - 1].endswith("符文")), None)
            if name:
                runes[rune["id"]] = {"name": name}
            missing.append(f"rune {english}: no fitting card ({[len(c) - 1 for c in cards]} lines, English {want}){'; name only' if name else ''}")
            continue
        runes[rune["id"]] = {"name": card[0], "effect": card[1:]}

    out = {
        "source": "poe2db.tw (流亡2編年史, CC BY-NC-SA 3.0; game texts by Grinding Gear Games), tools/zh_tw_poe2db.py",
        "islands": islands,
        "rumours": texts,
        "runes": runes,
    }
    target = ROOT / "data/names/zh-TW-expedition.json"
    target.write_text(json.dumps(out, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(f"{target.relative_to(ROOT)}: {len(islands)} islands, {len(texts)} rumours, {len(runes)} runes")
    for m in missing:
        print("missing:", m)


if __name__ == "__main__":
    main()
