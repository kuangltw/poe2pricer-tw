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

    def first_wording(entry):
        for m in entry.get("matchers", []):
            if isinstance(m.get("string"), str) and not m.get("negate"):
                return m["string"]
        return None

    by_ref, by_trade, by_stat = {}, {}, {}
    for e in stats:
        wording = first_wording(e)
        if wording is None:
            continue
        by_ref.setdefault(e.get("ref"), wording)
        if isinstance(e.get("id"), str):
            by_stat.setdefault(e["id"], wording)
        for ids in (e.get("trade", {}).get("ids", {}) or {}).values():
            for trade_id in ids:
                by_trade.setdefault(trade_id, wording)

    lines, missing = {}, []
    for path in ("data/waystones/mods.json", "data/tablets/mods.json"):
        data = json.loads((ROOT / path).read_text(encoding="utf-8"))
        for mod in data["mods"]:
            for line in mod["lines"]:
                text = line["text"]
                wording = by_ref.get(text) or by_trade.get(line.get("trade")) or by_stat.get(line.get("stat"))
                if wording:
                    # "an additional Shrine": the English line has no number, the shared
                    # Chinese wording has one ("#個額外神殿"); it is one.
                    if "#" not in text:
                        wording = wording.replace("#", "1")
                    lines[text] = wording
                else:
                    missing.append(text)

    names = {}
    wanted = {k["name"] for k in json.loads((ROOT / "data/tablets/mods.json").read_text(encoding="utf-8"))["kinds"]}
    for item in items:
        if item.get("refName") in wanted and item.get("name"):
            names.setdefault(item["refName"], item["name"])
    missing += sorted(wanted - names.keys())

    out = {
        "source": f"ExileAppraiser {PIN[:7]} data/poe2/cmn-Hant (MIT), tools/zh_tw_ui_text.py",
        "names": dict(sorted(names.items())),
        "lines": dict(sorted(lines.items())),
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
