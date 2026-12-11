"""试听对比用：按新转换规则重生成指定曲目，输出到目标目录。

用法：python trial_gen.py <输出目录>
"""
import json
import os
import sys

ROOT = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, ROOT)
from batch_gen import convert  # noqa: E402

WANT = {
    "春日影长版": "VbZEgzK6A0D2",
    "春日影2": "zJEg6rN_jlfd",
    "新宿决战雨爱": "WdXeYzS4BdsE",
    "不眠之夜": "N7lPyCCSfwNf",
    "喀秋莎": "HyRKelT7J7eZ",
}


def main():
    outdir = sys.argv[1]
    cat = {s["id"]: s for s in json.load(open(os.path.join(ROOT, "work", "catalog.json"), encoding="utf-8"))}
    for name, sid in WANT.items():
        text, st = convert(cat, cat[sid])
        path = os.path.join(outdir, f"new-{name}.txt")
        open(path, "w", encoding="utf-8", newline="\r\n").write(text)
        print(f"{name:8s} 音{st['notes']:4d} token{st['tokens']:5d} "
              f"时长{st['seconds']:6.1f}s 连奏{'Y' if st['legato'] else 'N'} 压缩{st['cut']:g}拍")


if __name__ == "__main__":
    main()
