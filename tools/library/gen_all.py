"""批量生成本程序可读的曲谱文本，写入工作副本文档，并产出清单。

筛选规则（数值都来自 scan.json 的实测结果）：
- 只要原调可吹（cover_raw ≥ 0.98）或按谱面移调后可吹（cover_shift ≥ 0.98）
- 音数 20–1200，时长 15–300 秒
- 排除标题带明显质量标注的（瑕疵 / 吞音 / 未完成 / 测试）
"""
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, ROOT)
from batch_gen import clean_title, convert  # noqa: E402

WORK = os.path.join(ROOT, "work")
REPO_SCORES = os.path.abspath(os.path.join(ROOT, "..", "..", "src", "DeltaHarmonica", "scores"))
BAD_WORDS = ("瑕疵", "吞音", "未完成", "测试", "问题很", "半成品")
# 用户手动剔除的曲目：谱面质量差（缺音、多声部混乱），不再进库
EXCLUDE_TITLE_WORDS = ("春日影", "雨爱")


def safe_name(title, author, used):
    base = re.sub(r'[\\/:*?"<>|\r\n\t]', " ", clean_title(title)).strip()
    base = re.sub(r"\s+", " ", base)
    base = base[:60].rstrip()
    if author and author.strip() and author.strip() not in base:
        base = f"{base} - {author.strip()[:20]}"
    base = re.sub(r'[\\/:*?"<>|\r\n\t]', " ", base).strip()[:80]
    name, i = base, 2
    while name.lower() in used:
        name = f"{base} ({i})"
        i += 1
    used.add(name.lower())
    return name


def main():
    catalog = {s["id"]: s for s in json.load(open(os.path.join(WORK, "catalog.json"), encoding="utf-8"))}
    scan = json.load(open(os.path.join(WORK, "scan.json"), encoding="utf-8"))

    picked, skipped = [], {"音域": 0, "长度": 0, "质量标注": 0, "重复": 0, "指定排除": 0}
    seen_sig = set()
    for r in scan:
        playable = r["cover_raw"] >= 0.98 or r["cover_shift"] >= 0.98
        if not playable:
            skipped["音域"] += 1
            continue
        if not (20 <= r["notes"] <= 1200 and 15 <= r["seconds"] <= 300):
            skipped["长度"] += 1
            continue
        if any(w in r["title"] for w in EXCLUDE_TITLE_WORDS):
            skipped["指定排除"] += 1
            continue
        if any(w in r["title"] for w in BAD_WORDS):
            skipped["质量标注"] += 1
            continue
        # 同一首曲在曲库里可能有多个上传版本：标题、音数、BPM、时长都相同即视为重复
        sig = (re.sub(r"\s+", "", r["title"]).lower(), r["notes"], round(r["bpm"]), round(r["seconds"] / 10))
        if sig in seen_sig:
            skipped["重复"] += 1
            continue
        seen_sig.add(sig)
        picked.append(r)

    os.makedirs(REPO_SCORES, exist_ok=True)
    # 手工维护的曲谱不参与批量生成，也不被清理
    keep = {"嘉豪小曲"}
    if os.path.isdir(REPO_SCORES):
        for f in os.listdir(REPO_SCORES):
            if f.endswith(".txt") and os.path.splitext(f)[0] not in keep:
                os.remove(os.path.join(REPO_SCORES, f))

    used = {k.lower() for k in keep}
    manifest, fails = [], []
    for r in picked:
        song = catalog[r["id"]]
        try:
            text, stats = convert(catalog, song)
        except Exception as e:
            fails.append((r["title"], f"{type(e).__name__}: {e}"))
            continue
        if stats["notes"] and stats["dropped"] / max(1, stats["notes"]) > 0.03:
            fails.append((r["title"], f"超音域丢弃过多 {stats['dropped']} 音"))
            continue
        name = safe_name(r["title"], r["author"], used)
        path = os.path.join(REPO_SCORES, f"{name}.txt")
        open(path, "w", encoding="utf-8", newline="\r\n").write(text)
        manifest.append({
            "file": f"{name}.txt", "id": r["id"], "title": r["title"], "author": r["author"],
            "bpm": r["bpm"], "shift": stats["shift"], "src_notes": r["notes"],
            "out_notes": stats["notes"], "tokens": stats["tokens"], "dropped": stats["dropped"],
            "cut_beats": round(stats["cut"], 2), "seconds": round(stats["seconds"], 1),
        })

    json.dump(manifest, open(os.path.join(WORK, "manifest.json"), "w", encoding="utf-8"),
              ensure_ascii=False, indent=1)

    total_bytes = sum(os.path.getsize(os.path.join(REPO_SCORES, m["file"])) for m in manifest)
    print(f"收录 {len(manifest)} 首，跳过 {skipped}，生成失败 {len(fails)}")
    for f in fails[:5]:
        print("  失败:", f)
    print(f"文本总体积 {total_bytes/1024/1024:.2f} MB，平均每首 {total_bytes/1024/len(manifest):.1f} KB")
    secs = sorted(m["seconds"] for m in manifest)
    print(f"时长 中位 {secs[len(secs)//2]:.0f}s，最短 {secs[0]:.0f}s，最长 {secs[-1]:.0f}s")
    print(f"移调曲目 {sum(1 for m in manifest if m['shift'])} 首，舍弃超音域音的 "
          f"{sum(1 for m in manifest if m['dropped'])} 首")

    print("\n收录样例（按原音数排序前 12）：")
    for m in sorted(manifest, key=lambda x: -x["src_notes"])[:12]:
        print(f"  {m['src_notes']:4d}音 {m['bpm']:5.1f}BPM {m['seconds']:5.0f}s  {m['file'][:52]}")


if __name__ == "__main__":
    main()
