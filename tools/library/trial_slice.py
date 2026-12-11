"""试听对比用：按秒截取曲谱文本片段，保留头部注释。

用法：python trial_slice.py 输入.txt 输出.txt 秒数
"""
import re
import sys

BPM_RE = re.compile(r"^@bpm=([0-9.]+)", re.M)
TOKEN_RE = re.compile(r"^(0|[#]?[0-9]+[',]*)([_.\-]*)$")


def token_beats(suffix: str) -> float:
    """与 ScoreParser 同口径：无后缀 1 拍，每个 `_` 减半，`.` 乘 1.5（只一次），每个 `-` 加 1 拍。"""
    mul, dotted, add = 1.0, False, 0.0
    for ch in suffix:
        if ch == "_":
            mul *= 0.5
        elif ch == ".":
            if not dotted:
                mul *= 1.5
                dotted = True
        elif ch == "-":
            add += 1.0
    return mul + add


def main():
    src, dst, seconds = sys.argv[1], sys.argv[2], float(sys.argv[3])
    text = open(src, encoding="utf-8-sig").read().replace("\r\n", "\n")
    head, _, body = text.partition("\n\n")
    bpm = float(BPM_RE.search(head).group(1))
    limit = seconds * bpm / 60.0

    out, total = [], 0.0
    for tok in body.split():
        m = TOKEN_RE.match(tok)
        if not m:
            out.append(tok)
            continue
        b = token_beats(m.group(2))
        if b == 0:
            out.append(tok)
            continue
        if total + b > limit:
            break
        out.append(tok)
        total += b
    open(dst, "w", encoding="utf-8", newline="\r\n").write(head + "\n\n" + " ".join(out) + "\n")
    print(f"{dst}  {total:.1f} 拍 / {total * 60 / bpm:.1f} 秒 / {len(out)} token")


if __name__ == "__main__":
    main()
