"""通过 GitHub Git Data API 提交，内容直接取自本地 git 对象库。

关键点：从 `git ls-tree` / `git cat-file blob` 取**规范化后**的字节（而不是工作区
文件），否则 .gitattributes 的换行规范化会让远程 tree 与本地 tree 不一致。

流程：blob(逐文件) -> tree -> commit(parents 为空) -> force 更新 refs/heads/main
"""
import base64
import datetime
import json
import subprocess
import sys
import urllib.error
import urllib.request

REPO = "KanzakiD/ToDeltaHarmonicaPlayer"
PROXY = "http://127.0.0.1:54637"

with open("../.ghtoken", encoding="utf-8") as fh:
    TOKEN = fh.read().strip()

opener = urllib.request.build_opener(
    urllib.request.ProxyHandler({"http": PROXY, "https": PROXY})
)


def api(method, path, payload=None):
    url = "https://api.github.com" + path
    data = json.dumps(payload, ensure_ascii=False).encode("utf-8") if payload is not None else None
    req = urllib.request.Request(url, data=data, method=method)
    for k, v in (
        ("Authorization", "token " + TOKEN),
        ("Accept", "application/vnd.github+json"),
        ("Content-Type", "application/json; charset=utf-8"),
        ("User-Agent", "TDHP-release"),
    ):
        req.add_header(k, v)
    try:
        with opener.open(req, timeout=120) as r:
            body = r.read().decode("utf-8")
            return json.loads(body) if body else None
    except urllib.error.HTTPError as e:
        print(f"!! {method} {path} -> {e.code}", file=sys.stderr)
        print(e.read().decode("utf-8", "replace")[:800], file=sys.stderr)
        raise


def iso_date(raw):
    """'1796925686 +0800' -> '2026-12-11T02:01:26+08:00'（GitHub 只认 ISO 8601）"""
    ts, tz = raw.split(" ")
    sign = -1 if tz[0] == "-" else 1
    offset = datetime.timedelta(hours=sign * int(tz[1:3]), minutes=sign * int(tz[3:5]))
    dt = datetime.datetime.fromtimestamp(int(ts), datetime.timezone(offset))
    return dt.isoformat()


def git(*args, binary=False):
    r = subprocess.run(["git", "-c", "core.quotepath=false", *args],
                       capture_output=True, check=True)
    return r.stdout if binary else r.stdout.decode("utf-8").strip()


def main():
    head = git("rev-parse", "HEAD")
    tree_sha_local = git("rev-parse", "HEAD^{tree}")
    print(f"本地 HEAD {head[:8]} tree {tree_sha_local[:8]}")

    raw_commit = git("cat-file", "-p", "HEAD", binary=True).decode("utf-8")
    header, _, message = raw_commit.partition("\n\n")

    meta = {}
    for line in header.splitlines():
        key, _, val = line.partition(" ")
        meta[key] = val
    author_name, author_rest = meta["author"].split(" <", 1)
    author_email, author_date = author_rest.split("> ", 1)
    committer_name, committer_rest = meta["committer"].split(" <", 1)
    committer_email, committer_date = committer_rest.split("> ", 1)

    entries = git("ls-tree", "-r", "-z", "HEAD", binary=True).split(b"\0")
    tree = []
    count = 0
    for item in entries:
        if not item:
            continue
        info, _, path = item.partition(b"\t")
        mode, otype, sha = info.decode().split()
        assert otype == "blob"
        content = git("cat-file", "blob", sha, binary=True)
        blob = api("POST", f"/repos/{REPO}/git/blobs", {
            "content": base64.b64encode(content).decode("ascii"),
            "encoding": "base64",
        })
        if blob["sha"] != sha:
            print(f"  ! sha 不一致 {path.decode()}: 远程 {blob['sha'][:8]} 本地 {sha[:8]}")
        tree.append({"path": path.decode("utf-8"), "mode": mode, "type": "blob", "sha": sha})
        count += 1
        print(f"  [{count:2d}] {path.decode('utf-8')} ({len(content)} B)")

    new_tree = api("POST", f"/repos/{REPO}/git/trees", {"tree": tree})
    print("远程 tree:", new_tree["sha"])
    print("本地 tree:", tree_sha_local, "-> 一致" if new_tree["sha"] == tree_sha_local else "-> 不一致")

    commit = api("POST", f"/repos/{REPO}/git/commits", {
        "message": message,
        "tree": new_tree["sha"],
        "parents": [],
        "author": {"name": author_name, "email": author_email, "date": iso_date(author_date)},
        "committer": {"name": committer_name, "email": committer_email, "date": iso_date(committer_date)},
    })
    print("远程 commit:", commit["sha"])
    print("本地 commit:", head, "-> 一致" if commit["sha"] == head else "-> 不一致")

    api("PATCH", f"/repos/{REPO}/git/refs/heads/main",
        {"sha": commit["sha"], "force": True})
    print("refs/heads/main ->", commit["sha"])


if __name__ == "__main__":
    main()
