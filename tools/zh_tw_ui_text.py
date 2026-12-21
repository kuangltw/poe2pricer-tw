"""Traditional Chinese (zh-TW) wording of the mod lines and tablet kinds shown in the
Waystones and Tablets tabs, for a program window set to 繁中 (display only: profiles, searches
and trade queries keep the English names).

Source: ExileAppraiser (MIT, https://github.com/Hsiung-Shao/exile-appraiser), its data/poe2
files that come from Exiled Exchange 2 (MIT) and the game: cmn-Hant/stats.ndjson (each mod
line in English, "ref", with the Chinese client's wordings, "matchers", and its trade ids) and
cmn-Hant/items.ndjson (Chinese name, "name", for each English name, "refName").
Pinned to one commit, so that the output only changes when PIN does.

A line is found by its English text first, then by its trade id, then by its stat id.
Writes data/names/zh-TW-ui.json and prints the lines it could not word.

    python tools/zh_tw_ui_text.py
"""

import json
import pathlib
import re
import urllib.request

PIN = "b87009cc0816476c45106b4337e7cddfef3f3865"
BASE = f"https://raw.githubusercontent.com/Hsiung-Shao/exile-appraiser/{PIN}/data/poe2/cmn-Hant/"
ROOT = pathlib.Path(__file__).resolve().parent.parent


def ndjson(name):
    with urllib.request.urlopen(BASE + name, timeout=60) as response:
        text = response.read().decode("utf-8")
    return [json.loads(line) for line in text.splitlines() if line.strip()]


def main():
    stats = ndjson("stats.ndjson")
    items = ndjson("items.ndjson")

    # Each entry lists the Chinese wordings of both signs ("更多"/"更少", "增加"/"減少"), and its
    # "negate" flag does not say which is which the same way for every entry ("#% less effect of
    # Curses on Monsters" comes with "更多效果" unflagged): the wording is chosen by what the
    # English line says. A "less", "reduced" or "fewer" line takes the first wording that says
    # 更少/減少/較少, a "more" or "increased" one the first that says 更多/增加; a line with
    # neither, or an entry without such a wording, the first unflagged one.
    lower_words = re.compile(r"\b(less|reduced|fewer)\b", re.IGNORECASE)
    higher_words = re.compile(r"\b(more|increased)\b", re.IGNORECASE)

    # Every wording of that sign, in the entry's order: some lines have several ("增加#%經驗獲得",
    # "增加#%你地圖內獲得的經驗", "增加#%地圖內所獲取的經驗量" — the tablet tooltip of 21.12.2026
    # showed the last), and the program reads and searches with all of them ("variants").
    def wordings_for(entry, english):
        strings = [(m["string"], bool(m.get("negate"))) for m in entry.get("matchers", []) if isinstance(m.get("string"), str)]
        wanted = ("更少", "減少", "較少") if lower_words.search(english) else ("更多", "增加") if higher_words.search(english) else ()
        # Not wordings: English left in the list, a stray "]", two lines in one.
        strings = [(text, negate) for text, negate in strings if not re.search(r"[A-Za-z\]\n]", text)]
        found = [text for text, _ in strings if wanted and any(w in text for w in wanted)]
        if not found:
            found = [text for text, negate in strings if not negate]
        return list(dict.fromkeys(found))

    def wording_for(entry, english):
        found = wordings_for(entry, english)
        return found[0] if found else None

    by_ref, by_trade, by_stat = {}, {}, {}
    for e in stats:
        if not e.get("matchers"):
            continue
        by_ref.setdefault(e.get("ref"), e)
        if isinstance(e.get("id"), str):
            by_stat.setdefault(e["id"], e)
        for ids in (e.get("trade", {}).get("ids", {}) or {}).values():
            for trade_id in ids:
                by_trade.setdefault(trade_id, e)

    lines, variants, missing = {}, {}, []
    for path in ("data/waystones/mods.json", "data/tablets/mods.json"):
        data = json.loads((ROOT / path).read_text(encoding="utf-8"))
        for mod in data["mods"]:
            for line in mod["lines"]:
                text = line["text"]
                entry = by_ref.get(text) or by_trade.get(line.get("trade")) or by_stat.get(line.get("stat"))
                wording = wording_for(entry, text) if entry else None
                if wording:
                    # "an additional Shrine": the English line has no number, the shared
                    # Chinese wording has one ("#個額外神殿"); it is one.
                    all_wordings = wordings_for(entry, text)
                    if "#" not in text:
                        wording = wording.replace("#", "1")
                        all_wordings = list(dict.fromkeys(w.replace("#", "1") for w in all_wordings))
                    lines[text] = wording
                    if len(all_wordings) > 1:
                        variants[text] = all_wordings
                else:
                    missing.append(text)

    # The kinds' implicit lines ("Adds Vaal Beacons to a Map"): an entry holds the implicit and
    # the uses line together ("Adds Vaal Beacons to a Map \n# use remaining" →
    # "在地圖內加入瓦爾烽塔\n剩餘#次使用次數"); the first line of each is the implicit's wording.
    kinds = json.loads((ROOT / "data/tablets/mods.json").read_text(encoding="utf-8"))["kinds"]
    for kind in kinds:
        implicit = kind["implicit"][0]
        for e in stats:
            if str(e.get("ref", "")).split("\n")[0].strip() == implicit and e.get("matchers"):
                lines[implicit] = e["matchers"][0]["string"].split("\n")[0].strip()
                break
        else:
            missing.append(implicit)

    names = {}
    wanted = {k["name"] for k in kinds}
    for item in items:
        if item.get("refName") in wanted and item.get("name"):
            names.setdefault(item["refName"], item["name"])
    missing += sorted(wanted - names.keys())

    out = {
        "source": f"ExileAppraiser {PIN[:7]} data/poe2/cmn-Hant (MIT), tools/zh_tw_ui_text.py",
        "names": dict(sorted(names.items())),
        "lines": dict(sorted(lines.items())),
        "variants": dict(sorted(variants.items())),
    }
    # The item names of the Chinese client by their English names, as data/names/de.json for
    # the German one (GameNames): what the remnant list and omen tooltips are read against.
    # Skill gems left out of it (no poe.ninja price to match them against): they go to their
    # own list, the English name of the gem a remnant row "技能等級 20：天墜" gives, for its
    # trade search (Market/GemPrices).
    client, gems = {}, {}
    for item in items:
        if item.get("refName") and item.get("name"):
            (gems if item.get("namespace") == "GEM" else client).setdefault(item["refName"], item["name"])
    out["gems"] = dict(sorted(gems.items()))
    names_file = ROOT / "data/names/zh-TW.json"
    names_file.write_text(json.dumps(dict(sorted(client.items())), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"{names_file.relative_to(ROOT)}: {len(client)} item names")

    target = ROOT / "data/names/zh-TW-ui.json"
    target.write_text(json.dumps(out, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(f"{target.relative_to(ROOT)}: {len(names)} names, {len(lines)} lines, {len(gems)} gems")
    for text in missing:
        print("not worded:", text)


if __name__ == "__main__":
    main()
