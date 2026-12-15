"""
Exports the trained Connect Four DQN to ONNX and writes golden test vectors for the
Unity parity tests, both from the SAME weights file so they can't get out of sync.

Usage
-----
    pip install torch numpy onnx onnxruntime
    # put DQN_plainCNN.pth (saved by the notebook) next to this script, then:
    python make_golden.py

Outputs
-------
    connect4_dqn.onnx            -> copy to  Assets/Models/
    golden.json                  -> copy to  Assets/Tests/
    blocked_move_examples.json   -> positions where the model's top score is a FULL column
                                    (use one for the "blocked move" demo)

Conventions (identical to the notebook and the Unity project)
-------------------------------------------------------------
    6 rows x 7 columns, row 0 = TOP row, pieces fall to the highest free row index.
    Game boards use 0 = empty, 1 = Player 1, 2 = Player 2.
    Model input is a [1, 1, 6, 7] float tensor where the model's own pieces are 1 and
    the opponent's are 2 (so for seat 2, colours are swapped before encoding).
"""
import json
import random
import sys
from pathlib import Path

ROWS, COLS = 6, 7
# All files live next to this script, whatever folder you run it from.
HERE = Path(__file__).resolve().parent
WEIGHTS = HERE / "DQN_plainCNN.pth"
ONNX_OUT = HERE / "connect4_dqn.onnx"
GOLDEN_OUT = HERE / "golden.json"
BLOCKED_OUT = HERE / "blocked_move_examples.json"
SEED = 12345
TOLERANCE = 1e-4


# ----------------------------------------------------------------------------
# Plain-Python Connect Four helpers (no torch needed)
# ----------------------------------------------------------------------------

def empty_board():
    return [[0] * COLS for _ in range(ROWS)]


def legal_cols(b):
    return [c for c in range(COLS) if b[0][c] == 0]


def drop(b, col, player):
    for r in range(ROWS - 1, -1, -1):
        if b[r][col] == 0:
            b[r][col] = player
            return r
    raise ValueError("column is full")


def wins(b, r, c):
    p = b[r][c]
    for dr, dc in ((0, 1), (1, 0), (1, 1), (1, -1)):
        n = 1
        for s in (1, -1):
            rr, cc = r + dr * s, c + dc * s
            while 0 <= rr < ROWS and 0 <= cc < COLS and b[rr][cc] == p:
                n += 1
                rr += dr * s
                cc += dc * s
        if n >= 4:
            return True
    return False


def encode(board, seat):
    """Model input from the point of view of `seat`: own pieces -> 1, opponent's -> 2."""
    return [0.0 if v == 0 else (1.0 if v == seat else 2.0) for row in board for v in row]


def random_position(rng, plies, prefilled=()):
    """
    A legal, not-yet-won position reached by random play. `prefilled` columns are first
    filled with alternating pieces (no vertical four), which makes full columns common.
    Keep prefilled to at most 2 columns so the prefill itself can never contain a win.
    """
    for _ in range(200):
        b = empty_board()
        start = rng.choice((1, 2))
        for col in prefilled:
            p = start
            for r in range(ROWS - 1, -1, -1):
                b[r][col] = p
                p = 3 - p
        p = rng.choice((1, 2))
        ok = True
        for _ in range(plies):
            cols = legal_cols(b)
            if not cols:
                break
            c = rng.choice(cols)
            r = drop(b, c, p)
            if wins(b, r, c):
                ok = False
                break
            p = 3 - p
        if ok:
            return b
    return None


def build_positions(rng):
    boards, seen = [], set()

    def add(b):
        if b is None:
            return
        key = tuple(tuple(row) for row in b)
        if key not in seen:
            seen.add(key)
            boards.append(b)

    add(empty_board())
    for _ in range(60):
        add(random_position(rng, rng.randint(1, 30)))
    for _ in range(40):   # positions with one or two full columns
        add(random_position(rng, rng.randint(0, 20), prefilled=rng.sample(range(COLS), rng.randint(1, 2))))
    return boards


# ----------------------------------------------------------------------------
# Model (class copied unchanged from the notebook)
# ----------------------------------------------------------------------------

def main():
    if not WEIGHTS.exists():
        sys.exit(
            "Can't find the trained weights file:\n"
            f"  {WEIGHTS}\n"
            "Run the notebook's last cell (it saves DQN_plainCNN.pth), copy that file into the folder "
            "above, then run this script again."
        )

    import numpy as np
    import torch
    import torch.nn as nn
    import torch.nn.functional as F

    class DQN(nn.Module):
        def __init__(self, outputs):
            super(DQN, self).__init__()
            self.conv1 = nn.Conv2d(1, 32, kernel_size=5, padding=2)
            self.conv2 = nn.Conv2d(32, 32, kernel_size=5, padding=2)
            self.conv3 = nn.Conv2d(32, 32, kernel_size=5, padding=2)
            self.conv4 = nn.Conv2d(32, 32, kernel_size=5, padding=2)
            self.conv5 = nn.Conv2d(32, 32, kernel_size=5, padding=2)
            self.conv6 = nn.Conv2d(32, 32, kernel_size=5, padding=2)
            self.conv7 = nn.Conv2d(32, 32, kernel_size=5, padding=2)

            linear_input_size = 6 * 7 * 32
            self.MLP1 = nn.Linear(linear_input_size, 50)
            self.MLP2 = nn.Linear(50, 50)
            self.MLP3 = nn.Linear(50, 50)
            self.MLP4 = nn.Linear(50, outputs)

        def forward(self, x):
            x = F.leaky_relu(self.conv1(x))
            x = F.leaky_relu(self.conv2(x))
            x = F.leaky_relu(self.conv3(x))
            x = F.leaky_relu(self.conv4(x))
            x = F.leaky_relu(self.conv5(x))
            x = F.leaky_relu(self.conv6(x))
            x = F.leaky_relu(self.conv7(x))
            x = x.view(x.size(0), -1)
            x = F.leaky_relu(self.MLP1(x))
            x = F.leaky_relu(self.MLP2(x))
            x = F.leaky_relu(self.MLP3(x))
            return self.MLP4(x)

    net = DQN(COLS)
    net.load_state_dict(torch.load(WEIGHTS, map_location="cpu"))
    net.eval()

    def q_values(inputs):
        """inputs: list of 42-float lists -> list of 7-float lists."""
        x = torch.tensor(inputs, dtype=torch.float32).view(-1, 1, ROWS, COLS)
        with torch.no_grad():
            return net(x).tolist()

    # ---- 1. Export ONNX (single self-contained file, opset 13, legacy exporter) ----
    dummy = torch.zeros(1, 1, ROWS, COLS)
    try:
        torch.onnx.export(
            net, (dummy,), str(ONNX_OUT),
            input_names=["board"], output_names=["q_values"],
            opset_version=13,
            dynamo=False,
        )
    except TypeError:   # PyTorch older than 2.5 has no `dynamo` argument (and already uses the legacy exporter)
        torch.onnx.export(
            net, (dummy,), str(ONNX_OUT),
            input_names=["board"], output_names=["q_values"],
            opset_version=13,
        )
    print(f"Wrote {ONNX_OUT}")

    # ---- 2. Golden vectors: every position for BOTH seats ----
    rng = random.Random(SEED)
    boards = build_positions(rng)
    cases = []
    for b in boards:
        for seat in (1, 2):
            cases.append({
                "board": [v for row in b for v in row],   # game coordinates, row-major, row 0 = top
                "seat": seat,
                "input": encode(b, seat),                  # what Unity's encoder must produce
            })
    qs = q_values([c["input"] for c in cases])
    for c, q in zip(cases, qs):
        c["q"] = q

    with open(GOLDEN_OUT, "w") as f:
        json.dump({"items": cases}, f)
    print(f"Wrote {GOLDEN_OUT}: {len(boards)} positions x 2 seats = {len(cases)} cases")

    top_full = sum(1 for c in cases if c["board"][int(np.argmax(c["q"]))] != 0)
    print(f"  {top_full} cases have a FULL column as the model's highest score")

    # ---- 3. Check the ONNX file against PyTorch (needs onnxruntime) ----
    try:
        import onnx
        import onnxruntime as ort
        onnx.checker.check_model(onnx.load(str(ONNX_OUT)))
        sess = ort.InferenceSession(str(ONNX_OUT), providers=["CPUExecutionProvider"])
        worst = 0.0
        for c in cases:
            x = np.array(c["input"], dtype=np.float32).reshape(1, 1, ROWS, COLS)
            out = np.asarray(sess.run(None, {"board": x})[0])[0]
            worst = max(worst, float(np.max(np.abs(out - np.array(c["q"], dtype=np.float32)))))
        print(f"  ONNX Runtime vs PyTorch, largest difference: {worst:.2e}")
        if worst > TOLERANCE:
            print("  FAILED: the exported ONNX file does not match the PyTorch model.")
            sys.exit(1)
    except ImportError:
        print("  (install onnx and onnxruntime to also verify the exported file here)")

    # ---- 4. Candidate positions for the "blocked move" demo ----
    examples = []
    for _ in range(4000):
        b = random_position(rng, rng.randint(6, 24), prefilled=rng.sample(range(COLS), rng.randint(1, 2)))
        if b is None:
            continue
        seat = rng.choice((1, 2))
        q = q_values([encode(b, seat)])[0]
        top = int(np.argmax(q))
        if b[0][top] != 0:   # highest score belongs to a full column
            legal = legal_cols(b)
            if not legal:
                continue
            best_legal = max(legal, key=lambda c: q[c])
            examples.append({
                "board": b, "seat": seat, "q": q,
                "unmasked_top_column": top, "best_legal_column": best_legal,
                "note": "columns are 0-based; the model's highest score is a full column",
            })
        if len(examples) >= 5:
            break
    with open(BLOCKED_OUT, "w") as f:
        json.dump(examples, f, indent=1)
    print(f"Wrote {BLOCKED_OUT}: {len(examples)} example positions")


if __name__ == "__main__":
    main()