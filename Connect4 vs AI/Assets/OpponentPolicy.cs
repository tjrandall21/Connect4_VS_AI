using System;

namespace Connect4.Core
{
    public enum Difficulty
    {
        /// <summary>Pure model: highest Q-value among legal columns.</summary>
        Normal,
        /// <summary>Model plus rule-based checks that take priority over the model's choice.</summary>
        Hard
    }

    /// <summary>Why a particular column was chosen. Log this in the replay.</summary>
    public enum MoveReason
    {
        /// <summary>The model's best legal column, used as is.</summary>
        Model,
        /// <summary>Hard mode: an immediate win overrode the model.</summary>
        WinNow,
        /// <summary>Hard mode: blocked an immediate opponent win.</summary>
        BlockOpponentWin,
        /// <summary>Hard mode: skipped a model choice that would hand the opponent an immediate win.</summary>
        AvoidBlunder,
        /// <summary>Hard mode: stopped the opponent from making an open three on the bottom row.</summary>
        BlockBottomRowTrap
    }

    public readonly struct MoveDecision
    {
        /// <summary>Column actually played.</summary>
        public readonly int Column;
        public readonly MoveReason Reason;
        /// <summary>Highest-scoring column among ALL 7 outputs, legal or not (can be a full column).</summary>
        public readonly int ModelTopColumn;
        /// <summary>Highest-scoring LEGAL column, i.e. what Normal mode would play.</summary>
        public readonly int ModelLegalColumn;

        public MoveDecision(int column, MoveReason reason, int modelTop, int modelLegal)
        {
            Column = column;
            Reason = reason;
            ModelTopColumn = modelTop;
            ModelLegalColumn = modelLegal;
        }

        /// <summary>True when the rule-based checks changed the model's (legal) choice.</summary>
        public bool WasOverridden => Column != ModelLegalColumn;
    }

    /// <summary>
    /// Turns the model's 7 Q-values into a column. Engine-independent.
    /// Call it when it is the model's turn: board.CurrentPlayer must be the model's seat.
    /// </summary>
    public static class OpponentPolicy
    {
        public static MoveDecision Choose(Connect4Board board, float[] q, Difficulty difficulty)
        {
            if (board == null) throw new ArgumentNullException(nameof(board));
            if (q == null || q.Length != Connect4Board.Cols)
                throw new ArgumentException("Expected 7 Q-values.", nameof(q));

            bool[] legal = board.GetLegalMask();
            int modelTop = ArgMax(q, _ => true);
            int modelLegal = ArgMax(q, c => legal[c]);
            if (modelLegal < 0)
                throw new InvalidOperationException("No legal moves available.");

            if (difficulty == Difficulty.Normal)
                return new MoveDecision(modelLegal, MoveReason.Model, modelTop, modelLegal);

            int me = board.CurrentPlayer;
            int opp = Connect4Board.Opponent(me);

            // 1. Take an immediate win (highest-scoring one if there are several).
            int win = ArgMax(q, c => legal[c] && board.WouldWin(c, me));
            if (win >= 0)
                return new MoveDecision(win, MoveReason.WinNow, modelTop, modelLegal);

            // 2. Block an immediate opponent win. If there are two different threats the
            //    game is lost anyway; we block the one the model likes best.
            int block = ArgMax(q, c => legal[c] && board.WouldWin(c, opp));
            if (block >= 0)
                return new MoveDecision(block, MoveReason.BlockOpponentWin, modelTop, modelLegal);

            // 3. Bottom-row trap: if the opponent could make an open three on the bottom row
            //    next turn (_ X X X _, an unstoppable double threat), force a move that prevents it.
            //    Among the moves that do, take the model's favourite that doesn't lose at once.
            if (OpponentCanCreateOpenThree(board, opp))
            {
                int trap = ArgMax(q, c => legal[c]
                                          && !AllowsOpponentWin(board, c, opp)
                                          && !AllowsOpenThree(board, c, opp));
                if (trap >= 0)
                    return new MoveDecision(trap, MoveReason.BlockBottomRowTrap, modelTop, modelLegal);
                // No move prevents it: fall through to the normal checks.
            }

            // 4. Prefer the model's best column that doesn't give the opponent a win next turn.
            int safe = ArgMax(q, c => legal[c] && !AllowsOpponentWin(board, c, opp));
            if (safe >= 0)
            {
                var reason = safe == modelLegal ? MoveReason.Model : MoveReason.AvoidBlunder;
                return new MoveDecision(safe, reason, modelTop, modelLegal);
            }

            // Every move loses immediately; just play the model's choice.
            return new MoveDecision(modelLegal, MoveReason.Model, modelTop, modelLegal);
        }

        /// <summary>After the current player drops in <paramref name="col"/>, can the opponent win at once?</summary>
        private static bool AllowsOpponentWin(Connect4Board board, int col, int opp)
        {
            var next = board.Clone();
            next.TryDrop(col);
            if (next.IsGameOver) return false;          // our move ended the game (e.g. a draw)
            for (int c = 0; c < Connect4Board.Cols; c++)
                if (next.WouldWin(c, opp)) return true;
            return false;
        }

        /// <summary>Could the opponent make an open three on the bottom row with a single move right now?</summary>
        private static bool OpponentCanCreateOpenThree(Connect4Board board, int opp)
        {
            for (int c = 0; c < Connect4Board.Cols; c++)
                if (board.CreatesOpenThreeOnBottomRow(c, opp)) return true;
            return false;
        }

        /// <summary>After the current player drops in <paramref name="col"/>, can the opponent still make an open three?</summary>
        private static bool AllowsOpenThree(Connect4Board board, int col, int opp)
        {
            var next = board.Clone();
            next.TryDrop(col);
            if (next.IsGameOver) return false;
            return OpponentCanCreateOpenThree(next, opp);
        }

        /// <summary>Index of the largest value among columns accepted by the filter, or -1 if none.</summary>
        private static int ArgMax(float[] q, Func<int, bool> allowed)
        {
            int best = -1;
            float bestQ = float.NegativeInfinity;
            for (int c = 0; c < q.Length; c++)
            {
                if (!allowed(c)) continue;
                if (best < 0 || q[c] > bestQ) { best = c; bestQ = q[c]; }
            }
            return best;
        }
    }
}