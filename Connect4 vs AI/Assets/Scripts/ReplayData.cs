using System;
using System.Collections.Generic;
using Connect4.Core;

namespace Connect4.Replays
{
    /// <summary>
    /// One move in a game, with everything needed to explain it later.
    /// Columns are 0-based here (the UI shows them 1-based).
    /// Public fields only: JsonUtility ignores properties and private fields.
    /// </summary>
    [Serializable]
    public class MoveRecord
    {
        public int moveNumber;          // 1-based
        public int player;              // 1 or 2 (the seat that moved)
        public bool byModel;            // true = AI move, false = human move
        public int[] boardBefore;       // 42 ints, row-major, row 0 = top, 0/1/2
        public int column;              // column actually played
        public int row;                 // row the piece landed on

        // Model scores for THIS position, from the mover's point of view.
        // For human moves these are "what the AI would have scored here".
        public float[] q;               // 7 Q-values, or null if unavailable
        public bool[] legal;            // 7 legal flags (false = full column = blocked)
        public int modelTopColumn;      // highest score among all 7 (may be a full column)
        public int modelLegalColumn;    // highest score among legal columns
        public int aiColumn;            // what OpponentPolicy picks here (rules included in Hard mode)
        public MoveReason aiReason;     // why aiColumn was picked
        public float chosenQ;           // score of the column actually played
        public float bestLegalQ;        // score of modelLegalColumn
        public int chosenRank;          // 1 = the model's favourite legal column

        // Rule-independent facts about the position (valid in any difficulty mode)
        public bool missedWin;          // could have won immediately but didn't
        public bool missedBlock;        // opponent threatened an immediate win and it wasn't blocked

        public bool HasScores => q != null && q.Length == Connect4Board.Cols && legal != null;
        public bool TopChoiceWasBlocked => HasScores && modelTopColumn >= 0 && !legal[modelTopColumn];
        public bool RuleTriggered => HasScores && aiReason != MoveReason.Model;
        public bool ChangedModelChoice => HasScores && aiColumn != modelLegalColumn;
        public bool MatchedAI => HasScores && column == aiColumn;
        public float QGap => HasScores ? bestLegalQ - chosenQ : 0f;

        public int LegalCount
        {
            get
            {
                if (legal == null) return 0;
                int n = 0;
                foreach (bool b in legal) if (b) n++;
                return n;
            }
        }
    }

    [Serializable]
    public class GameReplay
    {
        public int version = 1;
        public string createdAt;
        public string label;
        public int modelSeat;           // seat controlled by the AI (1 or 2)
        public Difficulty difficulty;   // AI mode used for the whole game
        public int winner;              // 0 = draw / unfinished
        public bool finished;
        public List<MoveRecord> moves = new List<MoveRecord>();

        public static int[] Flatten(int[,] board)
        {
            var flat = new int[Connect4Board.Rows * Connect4Board.Cols];
            for (int r = 0; r < Connect4Board.Rows; r++)
                for (int c = 0; c < Connect4Board.Cols; c++)
                    flat[r * Connect4Board.Cols + c] = board[r, c];
            return flat;
        }

        public static int[,] To2D(int[] flat)
        {
            var board = new int[Connect4Board.Rows, Connect4Board.Cols];
            for (int r = 0; r < Connect4Board.Rows; r++)
                for (int c = 0; c < Connect4Board.Cols; c++)
                    board[r, c] = flat[r * Connect4Board.Cols + c];
            return board;
        }

        /// <summary>How the human's moves compare with what the AI would have played.</summary>
        public HumanVsAiSummary CompareHumanToAI()
        {
            var s = new HumanVsAiSummary { worstMoveIndex = -1 };
            float gapSum = 0f;

            for (int i = 0; i < moves.Count; i++)
            {
                var m = moves[i];
                if (m.byModel) continue;
                s.humanMoves++;
                if (m.missedWin) s.missedWins++;
                if (m.missedBlock) s.missedBlocks++;
                if (!m.HasScores) continue;

                s.comparedMoves++;
                if (m.MatchedAI) s.matches++;
                gapSum += m.QGap;
                if (m.QGap > s.worstGap)
                {
                    s.worstGap = m.QGap;
                    s.worstMoveIndex = i;
                }
            }
            s.avgGap = s.comparedMoves > 0 ? gapSum / s.comparedMoves : 0f;
            return s;
        }
    }

    public class HumanVsAiSummary
    {
        public int humanMoves;
        public int comparedMoves;     // human moves that have model scores
        public int matches;           // human move == AI pick
        public int missedWins;
        public int missedBlocks;
        public float avgGap;          // mean (best legal score - score of human's move)
        public float worstGap;
        public int worstMoveIndex;    // index into GameReplay.moves, or -1

        public float MatchRate => comparedMoves > 0 ? (float)matches / comparedMoves : 0f;
    }
}