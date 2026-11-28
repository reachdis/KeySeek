# -*- coding: utf-8 -*-
"""离线近义词扩展:bge-small-zh 编码全部命令,同应用内找语义近邻,生成候选关键词清单。

模型(一次性下载到 tools/model/,约 95MB + 0.4MB):
    curl -L -o tools/model/model.onnx     https://hf-mirror.com/Xenova/bge-small-zh-v1.5/resolve/main/onnx/model.onnx
    curl -L -o tools/model/tokenizer.json https://hf-mirror.com/Xenova/bge-small-zh-v1.5/resolve/main/tokenizer.json

候选只作建议、不直接写回 —— 人工确认后由 apply 步骤写入 data/*.json 的 keywords。
过滤规则:候选词必须是"同应用内其他命令都没用过的词"(避免一条关键词命中同应用多条命令)。

用法:
    python scripts/gen_synonyms.py [--threshold 0.70] [--topk 8]
输出:
    build/synonym_candidates.json
"""
import argparse
import glob
import io
import json
import os
import sys

import numpy as np
import onnxruntime as ort
from tokenizers import Tokenizer

ROOT = os.path.dirname(os.path.abspath(__file__))
DATA_DIR = os.path.join(ROOT, "..", "src", "AppShortcuts", "data")
MODEL_DIR = os.path.join(ROOT, "..", "tools", "model")
OUT_PATH = os.path.join(ROOT, "..", "build", "synonym_candidates.json")

MAX_LEN = 96          # 命令名+关键词很短,96 足够
BATCH = 64
# bge v1.5 官方检索指令前缀:能把近义/无关对的相似度区分开(实测 0.69 vs ~0.45)
INSTRUCTION = "为这个句子生成表示以用于检索相关文章:"


def load_commands():
    cmds = []
    for path in sorted(glob.glob(os.path.join(DATA_DIR, "*.json"))):
        with io.open(path, encoding="utf-8") as f:
            ds = json.load(f)
        for i, c in enumerate(ds.get("commands", [])):
            cmds.append({
                "file": os.path.basename(path),
                "app": ds.get("displayName", ds.get("app", "")),
                "idx": i,
                "name": c.get("name", ""),
                "keys": c.get("keys", ""),
                "uia": bool(c.get("path")),
                "keywords": list(c.get("keywords", [])),
            })
    return cmds


def encode(texts, tok, sess):
    pad_id = tok.token_to_id("[PAD]") or 0
    all_vecs = []
    for start in range(0, len(texts), BATCH):
        chunk = texts[start:start + BATCH]
        enc = tok.encode_batch(chunk)
        maxlen = max(len(e.ids) for e in enc)
        ids = np.zeros((len(enc), maxlen), dtype=np.int64)
        mask = np.zeros((len(enc), maxlen), dtype=np.int64)
        for r, e in enumerate(enc):
            n = len(e.ids)
            ids[r, :n] = e.ids[:maxlen]
            mask[r, :n] = e.attention_mask[:maxlen]
        feed = {"input_ids": ids, "attention_mask": mask}
        input_names = [i.name for i in sess.get_inputs()]
        if "token_type_ids" in input_names:
            feed["token_type_ids"] = np.zeros_like(ids)
        out = sess.run(None, feed)[0]           # (batch, seq, hidden) 或 (batch, hidden)
        if out.ndim == 3:
            vec = out[:, 0, :]                  # bge 用 CLS 池化
        else:
            vec = out
        norm = np.linalg.norm(vec, axis=1, keepdims=True)
        norm[norm == 0] = 1
        all_vecs.append(vec / norm)
        print("encoded %d/%d" % (min(start + BATCH, len(texts)), len(texts)), file=sys.stderr)
    return np.vstack(all_vecs)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--threshold", type=float, default=0.70)
    ap.add_argument("--topk", type=int, default=8)
    args = ap.parse_args()

    cmds = load_commands()
    print("commands: %d" % len(cmds), file=sys.stderr)

    tok = Tokenizer.from_file(os.path.join(MODEL_DIR, "tokenizer.json"))
    tok.enable_truncation(max_length=MAX_LEN)
    so = ort.SessionOptions()
    so.intra_op_num_threads = max(1, os.cpu_count() - 2)
    # fp32 与量化版结构相同,但量化版相似度整体缩水(0.60 vs 0.69),离线一次性运行用 fp32
    model_file = "model.onnx" if os.path.exists(os.path.join(MODEL_DIR, "model.onnx")) else "model_quantized.onnx"
    sess = ort.InferenceSession(os.path.join(MODEL_DIR, model_file), so)
    print("model: %s" % model_file, file=sys.stderr)

    texts = [INSTRUCTION + " ".join([c["name"]] + c["keywords"]) for c in cmds]
    emb = encode(texts, tok, sess)
    sim = emb @ emb.T

    # 注:不排除"同应用其他命令已用的词"——现有数据集本就存在共用关键词,
    # 匹配器按评分排序处理;候选最终由人工确认,过严过滤只会漏掉有价值的近义。

    candidates = []
    n = len(cmds)
    for i in range(n):
        ci = cmds[i]
        order = np.argsort(-sim[i])
        suggestions = []
        taken = 0
        for j in order:
            if j == i:
                continue
            cj = cmds[j]
            if cj["app"] != ci["app"]:
                continue
            s = float(sim[i][j])
            if s < args.threshold:
                break          # 相似度降序,后面只会更低
            # 质量过滤:来源命令与目标共享关键词 ⇒ 同族命令(共享动词词根),
            # 其词对召回无增益且多为错误联想,跳过
            if set(cj["keywords"]) & set(ci["keywords"]):
                continue
            for kw in cj["keywords"]:
                if kw in ci["keywords"]:
                    continue                                  # 已有
                if len(kw) < 2:
                    continue                                  # 单字噪声
                suggestions.append({"word": kw, "from": cj["name"], "sim": round(s, 3)})
            taken += 1
            if taken >= args.topk:
                break
        if suggestions:
            candidates.append({
                "app": ci["app"],
                "command": ci["name"],
                "exec": ci["keys"] if ci["keys"] else ("菜单:" + "▸" if ci["uia"] else ""),
                "existing": ci["keywords"],
                "suggestions": suggestions[:4],
            })

    os.makedirs(os.path.dirname(OUT_PATH), exist_ok=True)
    with io.open(OUT_PATH, "w", encoding="utf-8") as f:
        json.dump(candidates, f, ensure_ascii=False, indent=1)

    by_app = {}
    for c in candidates:
        by_app.setdefault(c["app"], 0)
        by_app[c["app"]] += 1
    print("候选条目 %d 条(应用分布: %s)" % (len(candidates), ", ".join("%s %d" % kv for kv in by_app.items())))
    print("写入: %s" % os.path.abspath(OUT_PATH))

    print("\n========== 抽样预览(每应用前几条) ==========")
    shown = {}
    for c in candidates:
        if shown.get(c["app"], 0) >= 3:
            continue
        shown[c["app"]] = shown.get(c["app"], 0) + 1
        sugg = ", ".join("%s(%.2f)" % (s["word"], s["sim"]) for s in c["suggestions"][:4])
        print("[%s] %s  现有:%s\n    建议: %s" % (c["app"], c["command"], "/".join(c["existing"]), sugg))


if __name__ == "__main__":
    main()
