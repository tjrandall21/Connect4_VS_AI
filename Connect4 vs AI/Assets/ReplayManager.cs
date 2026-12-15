using System;
using System.IO;
using UnityEngine;
using Connect4.Core;

namespace Connect4.Replays
{
    /// <summary>What the replay shows at one cursor position.</summary>
    public sealed class ReplayFrame
    {
        public int Cursor;              // 0..Total-1 = move number Cursor+1; Cursor == Total = result frame
        public int Total;               // number of moves in the replay
        public bool IsFinal;
        public Connect4Board Board;     // position to draw: AFTER the move's piece has dropped
        public Connect4Board BoardBefore; // position the move was decided from (null on the result frame)
        public MoveRecord Move;         // the move just played (null on the result frame)
        public int Winner;              // only meaningful on the final frame
    }

    /// <summary>
    /// Add to your GameManager object. Records games, saves/loads them as JSON,
    /// and steps through them. Drawing is left to your board renderer and ReplayView
    /// via the FrameChanged event.
    /// </summary>
    public class ReplayManager : MonoBehaviour
    {
        [Header("Recording")]
        [SerializeField] bool autoSaveOnGameEnd = true;

        [Header("Playback")]
        [SerializeField] float secondsPerStep = 1.2f;

        /// <summary>
        /// (board, seat) -> 7 Q-values for that seat to move. Needed to score the human's
        /// positions. Set it from your GameManager, e.g.
        /// replay.Evaluator = (b, seat) => model.Evaluate(Encode(b.ToArray(), seat));
        /// </summary>
        public Func<Connect4Board, int, float[]> Evaluator;

        public GameReplay Replay { get; private set; }
        public HumanVsAiSummary Summary { get; private set; }
        public int Cursor { get; private set; }
        bool isPlaying;
        public bool IsPlaying
        {
            get => isPlaying;
            private set
            {
                if (isPlaying == value) return;
                isPlaying = value;
                PlayingChanged?.Invoke(value);
            }
        }
        public event Action<bool> PlayingChanged;
        public string LastSavedPath { get; private set; }
        public int MoveCount => Replay != null ? Replay.moves.Count : 0;
        public bool IsRecording => recording != null;

        public event Action<ReplayFrame> FrameChanged;
        public event Action<GameReplay> ReplayLoaded;

        GameReplay recording;
        float timer;
        bool warnedNoEvaluator;

        // ================================================================ recording

        /// <summary>Call at the start of every game.</summary>
        public void BeginGame(int modelSeat, Difficulty difficulty, string label = null)
        {
            recording = new GameReplay
            {
                createdAt = DateTime.Now.ToString("s"),
                label = label,
                modelSeat = modelSeat,
                difficulty = difficulty
            };
        }

        /// <summary>
        /// Call on the AI's turn BEFORE dropping the piece. q = raw model output,
        /// decision = result of OpponentPolicy.Choose.
        /// </summary>
        public void RecordModelMove(Connect4Board board, float[] q, MoveDecision decision)
        {
            Append(board, decision.Column, true, q, decision);
        }

        /// <summary>
        /// Call on the human's turn BEFORE dropping the piece. Uses Evaluator to ask
        /// "what would the AI have done here?" from the human's seat.
        /// </summary>
        public bool RecordHumanMove(Connect4Board board, int column)
        {
            // Full, off-board or game-over: record nothing and don't bother the model.
            if (!board.IsLegal(column)) return false;

            float[] q = null;
            MoveDecision decision = default;

            if (Evaluator != null && recording != null)
            {
                q = Evaluator(board, board.CurrentPlayer);
                decision = OpponentPolicy.Choose(board, q, recording.difficulty);
            }
            else if (!warnedNoEvaluator)
            {
                warnedNoEvaluator = true;
                Debug.LogWarning("ReplayManager.Evaluator is not set, so human moves can't be compared with the AI.");
            }
            return Append(board, column, false, q, decision);
        }

        /// <summary>Call when the game is over (after the last TryDrop).</summary>
        public void EndGame(Connect4Board finalBoard)
        {
            if (recording == null) return;
            recording.winner = finalBoard.Winner;
            recording.finished = true;

            var done = recording;
            recording = null;

            if (autoSaveOnGameEnd) Save(done);
            SetReplay(done);
        }

        bool Append(Connect4Board board, int column, bool byModel, float[] q, MoveDecision d)
        {
            if (recording == null)
            {
                Debug.LogWarning("ReplayManager.BeginGame was not called; move not recorded.");
                return false;
            }
            if (!board.IsLegal(column))
            {
                Debug.LogWarning($"Column {column} is not legal; move not recorded.");
                return false;
            }

            int me = board.CurrentPlayer;
            int opp = Connect4Board.Opponent(me);
            bool[] legal = board.GetLegalMask();

            var rec = new MoveRecord
            {
                moveNumber = recording.moves.Count + 1,
                player = me,
                byModel = byModel,
                boardBefore = GameReplay.Flatten(board.ToArray()),
                column = column,
                row = board.LowestEmptyRow(column),
                legal = legal,
                modelTopColumn = -1,
                modelLegalColumn = -1,
                aiColumn = -1
            };

            // Facts about the position that don't depend on the model or the difficulty.
            bool canWin = false, threat = false;
            for (int c = 0; c < Connect4Board.Cols; c++)
            {
                if (!legal[c]) continue;
                if (board.WouldWin(c, me)) canWin = true;
                if (board.WouldWin(c, opp)) threat = true;
            }
            rec.missedWin = canWin && !board.WouldWin(column, me);
            rec.missedBlock = threat && !canWin && !board.WouldWin(column, opp);

            if (q != null && q.Length == Connect4Board.Cols)
            {
                rec.q = (float[])q.Clone();
                rec.modelTopColumn = d.ModelTopColumn;
                rec.modelLegalColumn = d.ModelLegalColumn;
                rec.aiColumn = d.Column;
                rec.aiReason = d.Reason;
                rec.chosenQ = q[column];
                rec.bestLegalQ = q[d.ModelLegalColumn];

                int rank = 1;
                for (int c = 0; c < Connect4Board.Cols; c++)
                    if (legal[c] && q[c] > q[column]) rank++;
                rec.chosenRank = rank;
            }

            recording.moves.Add(rec);
            return true;
        }

        // ================================================================= save/load

        /// <summary>Write a replay (default: the one currently loaded) to JSON. Returns the path.</summary>
        public string Save(GameReplay replay = null)
        {
            replay = replay ?? Replay;
            if (replay == null) return null;

            string dir = Path.Combine(Application.persistentDataPath, "Replays");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"replay_{DateTime.Now:yyyyMMdd_HHmmss}.json");
            File.WriteAllText(path, JsonUtility.ToJson(replay, true));

            LastSavedPath = path;
            Debug.Log($"Replay saved to {path}");
            return path;
        }

        public bool Load(string path)
        {
            if (!File.Exists(path)) { Debug.LogWarning($"Replay not found: {path}"); return false; }
            return LoadFromJson(File.ReadAllText(path));
        }

        /// <summary>Also works with a TextAsset: manager.LoadFromJson(textAsset.text).</summary>
        public bool LoadFromJson(string json)
        {
            GameReplay r = null;
            try { r = JsonUtility.FromJson<GameReplay>(json); }
            catch (Exception e) { Debug.LogWarning($"Could not parse replay: {e.Message}"); }

            if (r == null || r.moves == null)
            {
                Debug.LogWarning("Replay file is empty or invalid.");
                return false;
            }
            SetReplay(r);
            return true;
        }

        /// <summary>Saved replay files, newest first.</summary>
        public string[] ListSavedReplays()
        {
            string dir = Path.Combine(Application.persistentDataPath, "Replays");
            if (!Directory.Exists(dir)) return new string[0];
            var files = Directory.GetFiles(dir, "*.json");
            Array.Sort(files, StringComparer.Ordinal);
            Array.Reverse(files);
            return files;
        }

        void SetReplay(GameReplay r)
        {
            IsPlaying = false;
            Replay = r;
            Summary = r.CompareHumanToAI();
            Cursor = 0;
            ReplayLoaded?.Invoke(r);
            Emit();
        }

        // ================================================================ playback

        public ReplayFrame GetFrame(int cursor)
        {
            if (Replay == null) return null;
            cursor = Mathf.Clamp(cursor, 0, MoveCount);

            var frame = new ReplayFrame { Cursor = cursor, Total = MoveCount };
            if (cursor < MoveCount)
            {
                var m = Replay.moves[cursor];
                frame.Move = m;
                frame.BoardBefore = Connect4Board.FromArray(GameReplay.To2D(m.boardBefore), m.player);
                frame.Board = frame.BoardBefore.Clone();
                frame.Board.TryDrop(m.column);   // show the position after the piece has dropped
            }
            else
            {
                var b = new Connect4Board();
                foreach (var m in Replay.moves) b.TryDrop(m.column);
                frame.IsFinal = true;
                frame.Board = b;
                frame.Winner = b.Winner;
            }
            return frame;
        }

        public bool GoTo(int cursor)
        {
            if (Replay == null) return false;
            cursor = Mathf.Clamp(cursor, 0, MoveCount);
            if (cursor == Cursor) return false;
            Cursor = cursor;
            Emit();
            return true;
        }

        public bool Next() => GoTo(Cursor + 1);
        public bool Previous() => GoTo(Cursor - 1);
        public void First() => GoTo(0);
        public void Last() => GoTo(MoveCount);                 // final position

        /// <summary>Jump to the last move, usually the winning one.</summary>
        public void GoToDecisiveMove() { if (MoveCount > 0) GoTo(MoveCount - 1); }

        public bool NextWhere(Predicate<MoveRecord> match)
        {
            for (int i = Cursor + 1; i < MoveCount; i++)
                if (match(Replay.moves[i])) return GoTo(i);
            return false;
        }

        public bool PreviousWhere(Predicate<MoveRecord> match)
        {
            for (int i = Cursor - 1; i >= 0; i--)
                if (match(Replay.moves[i])) return GoTo(i);
            return false;
        }

        // ---- Button-facing controls. Each one pauses autoplay first, so manual use never fights it.

        public void StepForward() { Pause(); Next(); }
        public void StepBack()    { Pause(); Previous(); }

        public void NextNoteworthy()     { Pause(); NextWhere(IsNoteworthy); }
        public void PreviousNoteworthy() { Pause(); PreviousWhere(IsNoteworthy); }

        /// <summary>
        /// A move is noteworthy if any of the following holds:
        ///   AI move: a rule check triggered, or the model's top score was a full (blocked) column.
        ///   Human move: it differed from the AI's pick, or it missed an immediate win or block.
        /// </summary>
        public static bool IsNoteworthy(MoveRecord m)
        {
            if (m.byModel) return m.RuleTriggered || m.TopChoiceWasBlocked;
            return (m.HasScores && !m.MatchedAI) || m.missedWin || m.missedBlock;
        }

        // Convenience jumps for a single reason (optional extra buttons)
        public void NextRuleOverride()    => NextWhere(m => m.byModel && m.RuleTriggered);
        public void NextBlockedTopChoice() => NextWhere(m => m.byModel && m.TopChoiceWasBlocked);
        public void NextDisagreement()    => NextWhere(m => !m.byModel && m.HasScores && !m.MatchedAI);
        public void NextMissedChance()    => NextWhere(m => !m.byModel && (m.missedWin || m.missedBlock));

        public void Play()
        {
            if (Replay == null) return;
            if (Cursor >= MoveCount) GoTo(0);
            timer = 0f;
            IsPlaying = true;
        }

        public void Pause() => IsPlaying = false;
        public void TogglePlay() { if (IsPlaying) Pause(); else Play(); }

        void Update()
        {
            if (!IsPlaying) return;
            timer += Time.unscaledDeltaTime;
            if (timer < secondsPerStep) return;
            timer = 0f;
            if (!Next()) IsPlaying = false;
        }

        void Emit()
        {
            var frame = GetFrame(Cursor);
            if (frame != null) FrameChanged?.Invoke(frame);
        }
    }
}