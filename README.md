# Connect Four vs. a Trained Opponent (Unity)

A small Unity Connect Four game where the opponent is a neural network. A Deep Q-Network trained by reinforcement learning is run inside Unity through the Inference Engine package. The game turns the board into the model's input, turns its scores into legal moves, and records every game so it can be replayed with the model's per-column scores shown for each move.

The model comes from [neoyung/connect-4](https://github.com/neoyung/connect-4), a reinforcement learning agent trained without prior human knowledge.

![The main game view](Screenshots/MidGame.png)

## Features

- **Playable opponent** powered by an ONNX model running in Unity (CPU backend).
- **Random seat each game**: the AI sometimes moves first and sometimes second (or force either from the dropdown).
- **Illegal moves are blocked**: full columns are masked out before the AI picks a move.
- **Two difficulty modes**: *Normal* (the model alone) and *Hard* (the model plus rule-based safety checks).
- **Replay system**: every game is saved as JSON and can be stepped through, with the model's 7 column scores, blocked columns, rule overrides, and a comparison of your moves with what the AI would have played.

## How it works

### Board encoding

The network expects a single-channel image of the board:

| Property | Value |
|---|---|
| Tensor shape | `[1, 1, 6, 7]` (batch, channel, rows, columns), float32 |
| Cell values | `0` = empty, `1` = the model's pieces, `2` = the opponent's pieces |
| Orientation | Row 0 is the **top** row; pieces fall to the highest free row index |
| Layout | Row-major (`index = row * 7 + column`) |

The training notebook only ever played as Player 1, so the encoder always shows the model's own pieces as `1`, whichever seat it has in the game. The model's output is 7 Q-values, one per column. They are estimated values, not probabilities.

### Choosing a move

1. Encode the board from the AI's point of view and run the model.
2. Mask full columns (they can never be chosen, even if the model scores them highest).
3. Pick the highest-scoring legal column. In Hard mode, the rule checks below run first.

Q-values for full columns were never trained, because the training code only selected legal actions. Their scores are arbitrary, which is why masking is required and not just a safety net.

### Difficulty modes

| Mode | Behaviour |
|---|---|
| **Normal** | The model's best legal column. |
| **Hard** | The checks below, in priority order. The first one that applies decides the move. |

Hard mode checks, in order:

1. **Win now**: play an immediate winning move.
2. **Block**: block an immediate opponent win.
3. **Bottom-row trap**: stop the opponent from making an open three on the bottom row (`_ X X X _`), which is an unstoppable double threat. The AI picks the model's favourite among the moves that prevent it.
4. **Avoid blunders**: skip any move that lets the opponent win next turn.
5. Otherwise, the model's best legal column.

Every decision records why it was made, so rule-based moves are always labelled in the replay and never credited to the model.

### Replays

Each game is saved to `Application.persistentDataPath/Replays/replay_<timestamp>.json`. For every move the file stores the board before the move, who moved, the column and row, the 7 scores, the legal-move mask, the model's top column, its best legal column, the AI's pick and the reason for it, and whether a win or block was missed.

The replay view shows:

- The board **after** each move, with the newly dropped piece highlighted.
- A bar for each column with its score. Full columns are marked blocked, and the played and AI-preferred columns are marked. Bar heights are scaled within each position and the printed number is the real score.
- A text explanation of the move, including any rule override, and whether the override changed the model's choice.
- For **your** moves: where the model ranks your move among the legal columns, what the AI would have played, the score gap, and whether you missed an immediate win or block.
- A game summary: how often you matched the AI, the average score gap, and missed wins and blocks.

Controls: toggle autoplay, step forward and back, and jump to the next or previous **noteworthy** move. A move is noteworthy if it was an AI move where a rule check triggered or the model's top score was a full column, or a human move that differed from the AI's pick or missed an immediate win or block.

## Requirements

- Unity 6000.6 or newer
- The **Inference Engine** package (`com.unity.sentis`) from the Package Manager.

## Getting started

1. Clone the repository and open the project folder in Unity.
2. Let Unity import the packages. If the Inference Engine package is missing, install it from **Window > Package Manager > Unity Registry**.
3. Check that `connect4_dqn.onnx` is in `Assets/Models/` and imported as a model asset.
4. Open the main scene and press Play.

### Game settings (Inspector, on the GameManager object)

| Setting | Purpose |
|---|---|
| **Difficulty** | Normal or Hard. Each game locks in the value when it starts. |
| **First Move** | `Random` (coin flip), `AiFirst`, or `HumanFirst`. |
| **Seed** | `-1` for a different seed every run; `0` or higher for reproducible seat assignment. |

Player 1 always moves first. "AI moves first" means the AI has seat 1 that game.

## The model

The network was trained in the upstream repository's notebook (`connect_X.ipynb`):

- 7 convolutional layers (5×5, 32 channels, padding 2), then 3 hidden layers of 50 units, then 7 outputs, using leaky ReLU.
- Trained against a **random** opponent, always playing Player 1 and moving first.
- The notebook's saved output reports roughly a 0.89 to 0.97 win rate against a random opponent.

### Exporting your own weights

The repository includes the exported `.onnx` file. To re-export, run the notebook to get `DQN_plainCNN.pth` (or use the weights from the upstream repo), then:

```python
import torch
net = DQN(7)                                   # class copied unchanged from the notebook
net.load_state_dict(torch.load("DQN_plainCNN.pth", map_location="cpu"))
net.eval()

torch.onnx.export(
    net, torch.zeros(1, 1, 6, 7), "connect4_dqn.onnx",
    input_names=["board"], output_names=["q_values"],
    opset_version=13,
    dynamo=False,      # legacy exporter; the new one ignores low opset versions
)
```


### Verifying the integration

5 Tests are included to verify the model integration within Unity. These tests are run through Unity's Test Runner window.

1: `Encoder_MatchesPythonInput_Exactly`: The C# board encoder produces the exact same 42 numbers as the python version.

2: `SeatTwo_EncodesAsTheColourSwapOfSeatOne`: Playing as seat 2 gives the same input as seat 1 with the colors swapped.

3: `Model_MatchesPyTorch_OnPythonInputs`: The imported ONNX model gives the same 7 scores as PyTorch, which isolates the import and inference.

4: `EndToEnd_EncodeThenEvaluate_MatchesPyTorch`: Encode and then run gives the same scores, which is the full integration.

5: `NormalMode_PicksBestLegalColumn_FromGoldenScores`: The masking picks the best legal column and never an illegal one.

## Project structure

| Script | Role |
|---|---|
| `Connect4Board.cs` | Engine-independent rules: legal moves, drops, undo, win/draw detection, bottom-row open-three detection. |
| `OpponentPolicy.cs` | Turns the 7 scores into a move; Normal and Hard modes; records the reason for each move. |
| `Connect4Model.cs` | Loads the ONNX model, encodes the board, and returns the 7 Q-values. |
| `OpponentController.cs` | Holds the model for the AI. |
| `GameManager.cs` | Seats, turn flow, difficulty, recording, and replay mode. |
| `Board.cs` | Board rendering, column input, AI turn timing, last-move highlight. |
| `ReplayData.cs` | Serializable replay format and the human-vs-AI summary. |
| `ReplayManager.cs` | Recording, saving and loading replays, and playback controls. |
| `ReplayView.cs` | Score bars and the move explanations. |

The rules in `Connect4Board.cs` and `OpponentPolicy.cs` have no Unity dependencies, so they can be tested without running the game.

## Known limitations

- The model was only trained as the **first player against a random opponent**. It should be stronger when it moves first, and its play as the second player is untested and may be weaker.
- Because it was exclusively played against random play, it does not perform as well against human gameplay.
- Q-values describe the model's estimate and are not confidence levels. When your moves are compared with the AI, the scores for positions where you would be the second player are the least reliable.
- Hard mode adds hand-written rules on top of the model. When analysing the model itself, use Normal mode, or treat moves labelled as rule overrides as the rules' decisions.

## Replay Examples

The Replay view features a game summary on the right, and a turn-by-turn breakdown on the left.

The turn breakdown shows what the Q-Scores are for each possible move. For AI turns, it shows which move got played, and if it differs from the highest Q-Score, explains why it didn't play the higher scoring move (Full column, or the added checks from hard mode)

For human turns, it shows which move the AI would have picked if it was in the same position and why, then shows the difference in Q scores between the move the AI would have played and what the human played. Finally, it points out if the player missed an immediate win or failed to block an immediate win for the AI.

#### Breakdown of an AI move
![](Screenshots/AI-Move.png)

#### Breakdown of a human move
![](Screenshots/Human-Move.png)

#### A missed block
![](Screenshots/Missed-Block.png)

#### The final move
![](Screenshots/Final-Move.png)

#### A full column is the best score
![](Screenshots/Blocked-Column.png)

## Credits

- Model and training notebook: [neoyung/connect-4](https://github.com/neoyung/connect-4).
- Inference: Unity Inference Engine.
