using System;
using System.Collections.Generic;
using System.Text;

namespace Connect4.Core
{
    /// <summary>
    /// Conventions (identical to the training notebook):
    ///   * 6 rows x 7 columns.
    ///   * Row 0 is the TOP row. Pieces fall to the highest free row index (row 5 first).
    ///   * Cell values: 0 = empty, 1 = Player1 ('O'), 2 = Player2 ('X').
    ///   * Player1 moves first.
    /// </summary>
    public sealed class Connect4Board
    {
        public const int Rows = 6;
        public const int Cols = 7;
        public const int Empty = 0;
        public const int Player1 = 1;
        public const int Player2 = 2;

        private readonly int[,] cells = new int[Rows, Cols];
        private readonly Stack<int> history = new Stack<int>();   // columns played, for Undo
        private List<(int row, int col)> winningCells = new List<(int, int)>();

        /// <summary>Player whose turn it is (1 or 2).</summary>
        public int CurrentPlayer { get; private set; } = Player1;

        /// <summary>Number of pieces on the board.</summary>
        public int MoveCount { get; private set; }

        /// <summary>0 while nobody has won, otherwise 1 or 2.</summary>
        public int Winner { get; private set; }

        /// <summary>Row/column of the most recent piece, or -1 if the board is empty.</summary>
        public int LastRow { get; private set; } = -1;
        public int LastCol { get; private set; } = -1;

        public bool IsFull => MoveCount == Rows * Cols;
        public bool IsDraw => Winner == Empty && IsFull;
        public bool IsGameOver => Winner != Empty || IsFull;

        /// <summary>The cells forming the winning line (empty list if no winner).</summary>
        public IReadOnlyList<(int row, int col)> WinningCells => winningCells;

        public int this[int row, int col] => cells[row, col];

        public static int Opponent(int player) => 3 - player;

        // ---------------------------------------------------------------- setup

        public Connect4Board() { }

        /// <summary>Clear the board and start a new game (Player1 to move).</summary>
        public void Reset()
        {
            Array.Clear(cells, 0, cells.Length);
            history.Clear();
            winningCells = new List<(int, int)>();
            CurrentPlayer = Player1;
            MoveCount = 0;
            Winner = Empty;
            LastRow = LastCol = -1;
        }

        public Connect4Board Clone()
        {
            var copy = new Connect4Board();
            Array.Copy(cells, copy.cells, cells.Length);
            // Stack<T> enumerates newest-first, so reverse to preserve order.
            var cols = history.ToArray();
            for (int i = cols.Length - 1; i >= 0; i--) copy.history.Push(cols[i]);
            copy.winningCells = new List<(int, int)>(winningCells);
            copy.CurrentPlayer = CurrentPlayer;
            copy.MoveCount = MoveCount;
            copy.Winner = Winner;
            copy.LastRow = LastRow;
            copy.LastCol = LastCol;
            return copy;
        }

        /// <summary>
        /// Build a position from a [6,7] array (row 0 = top, values 0/1/2).
        /// Validates shape, values and gravity. Undo is not available for such positions
        /// back past the starting point.
        /// </summary>
        public static Connect4Board FromArray(int[,] source, int currentPlayer)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.GetLength(0) != Rows || source.GetLength(1) != Cols)
                throw new ArgumentException($"Board must be {Rows}x{Cols}.");
            if (currentPlayer != Player1 && currentPlayer != Player2)
                throw new ArgumentException("currentPlayer must be 1 or 2.");

            var b = new Connect4Board();
            for (int c = 0; c < Cols; c++)
            {
                bool seenPiece = false;
                for (int r = 0; r < Rows; r++)
                {
                    int v = source[r, c];
                    if (v < Empty || v > Player2)
                        throw new ArgumentException($"Invalid cell value {v} at ({r},{c}).");
                    if (v != Empty) { seenPiece = true; b.MoveCount++; }
                    else if (seenPiece)
                        throw new ArgumentException($"Floating piece in column {c}.");
                    b.cells[r, c] = v;
                }
            }
            b.CurrentPlayer = currentPlayer;
            b.ScanForWinner();
            return b;
        }

        /// <summary>Copy of the board as a [6,7] array (row 0 = top), e.g. for the encoder.</summary>
        public int[,] ToArray()
        {
            var copy = new int[Rows, Cols];
            Array.Copy(cells, copy, cells.Length);
            return copy;
        }

        // --------------------------------------------------------------- legality

        public static bool IsValidColumn(int col) => col >= 0 && col < Cols;

        /// <summary>A column is legal if it is on the board, not full, and the game is still running.</summary>
        public bool IsLegal(int col) =>
            !IsGameOver && IsValidColumn(col) && cells[0, col] == Empty;

        public List<int> GetLegalColumns()
        {
            var list = new List<int>(Cols);
            for (int c = 0; c < Cols; c++)
                if (IsLegal(c)) list.Add(c);
            return list;
        }

        /// <summary>Length-7 mask: true where the column can be played.</summary>
        public bool[] GetLegalMask()
        {
            var mask = new bool[Cols];
            for (int c = 0; c < Cols; c++) mask[c] = IsLegal(c);
            return mask;
        }

        /// <summary>Row a piece dropped in this column would land on, or -1 if the column is full.</summary>
        public int LowestEmptyRow(int col)
        {
            if (!IsValidColumn(col)) return -1;
            for (int r = Rows - 1; r >= 0; r--)
                if (cells[r, col] == Empty) return r;
            return -1;
        }

        /// <summary>
        /// Would dropping a piece for <paramref name="player"/> in this column complete a line of 4?
        /// Does not change the board and ignores whose turn it is, so it can also be used to
        /// ask "could the opponent win here next turn?".
        /// </summary>
        public bool WouldWin(int col, int player)
        {
            if (!IsLegal(col)) return false;
            int row = LowestEmptyRow(col);
            cells[row, col] = player;
            bool win = FindLine(row, col, player, out _);
            cells[row, col] = Empty;
            return win;
        }

        /// <summary>
        /// Does the bottom row hold three of this player's pieces in a row with an empty,
        /// on-board cell at BOTH ends (e.g. _ X X X _)? Bottom-row cells can always be played
        /// at once, so such a player threatens to win in two places and can't be stopped.
        /// </summary>
        public bool HasOpenThreeOnBottomRow(int player)
        {
            int r = Rows - 1;
            for (int c = 1; c + 3 < Cols; c++)      // c = first of the three; c-1 and c+3 must be on the board
            {
                if (cells[r, c - 1] == Empty &&
                    cells[r, c] == player && cells[r, c + 1] == player && cells[r, c + 2] == player &&
                    cells[r, c + 3] == Empty)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Would dropping a piece for <paramref name="player"/> in this column create an open
        /// three on the bottom row? False for any drop that doesn't land on the bottom row.
        /// Does not change the board.
        /// </summary>
        public bool CreatesOpenThreeOnBottomRow(int col, int player)
        {
            if (!IsLegal(col) || LowestEmptyRow(col) != Rows - 1) return false;
            cells[Rows - 1, col] = player;
            bool found = HasOpenThreeOnBottomRow(player);
            cells[Rows - 1, col] = Empty;
            return found;
        }

        // ------------------------------------------------------------------ moves

        /// <summary>
        /// Drop a piece for CurrentPlayer. Returns false (and changes nothing) if the move is illegal.
        /// On success the turn passes to the opponent unless the game just ended.
        /// </summary>
        public bool TryDrop(int col, out int row)
        {
            row = -1;
            if (!IsLegal(col)) return false;

            row = LowestEmptyRow(col);
            int player = CurrentPlayer;
            cells[row, col] = player;
            history.Push(col);
            MoveCount++;
            LastRow = row;
            LastCol = col;

            if (FindLine(row, col, player, out var line))
            {
                Winner = player;
                winningCells = line;
            }
            else
            {
                CurrentPlayer = Opponent(player);
            }
            return true;
        }

        public bool TryDrop(int col) => TryDrop(col, out _);

        /// <summary>
        /// Take back the last move made with TryDrop. Handy for minimax when verifying
        /// the model's choices. Returns false if there is nothing to undo.
        /// </summary>
        public bool Undo()
        {
            if (history.Count == 0) return false;

            int col = history.Pop();
            int row = 0;
            while (row < Rows && cells[row, col] == Empty) row++;   // topmost piece in the column
            int player = cells[row, col];
            cells[row, col] = Empty;
            MoveCount--;

            CurrentPlayer = player;      // the player who made the undone move is to move again
            Winner = Empty;
            winningCells = new List<(int, int)>();

            if (history.Count > 0)
            {
                int prevCol = history.Peek();
                int prevRow = 0;
                while (prevRow < Rows && cells[prevRow, prevCol] == Empty) prevRow++;
                LastRow = prevRow;
                LastCol = prevCol;
            }
            else
            {
                LastRow = LastCol = -1;
            }
            return true;
        }

        // ------------------------------------------------------------ win checking

        private static readonly (int dr, int dc)[] Directions =
        {
            (0, 1),   // horizontal
            (1, 0),   // vertical
            (1, 1),   // diagonal down-right
            (1, -1),  // diagonal down-left
        };

        /// <summary>Is the piece at (row,col) part of a line of 4+ for the given player?</summary>
        private bool FindLine(int row, int col, int player, out List<(int row, int col)> line)
        {
            foreach (var (dr, dc) in Directions)
            {
                var run = new List<(int, int)> { (row, col) };
                for (int r = row + dr, c = col + dc; InBounds(r, c) && cells[r, c] == player; r += dr, c += dc)
                    run.Add((r, c));
                for (int r = row - dr, c = col - dc; InBounds(r, c) && cells[r, c] == player; r -= dr, c -= dc)
                    run.Add((r, c));

                if (run.Count >= 4)
                {
                    line = run;
                    return true;
                }
            }
            line = new List<(int, int)>();
            return false;
        }

        private static bool InBounds(int r, int c) => r >= 0 && r < Rows && c >= 0 && c < Cols;

        /// <summary>Full-board scan, used when a position is loaded rather than played.</summary>
        private void ScanForWinner()
        {
            Winner = Empty;
            winningCells = new List<(int, int)>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    int p = cells[r, c];
                    if (p != Empty && FindLine(r, c, p, out var line))
                    {
                        Winner = p;
                        winningCells = line;
                        return;
                    }
                }
        }

        // ------------------------------------------------------------------ debug

        /// <summary>Text rendering using the notebook's symbols (O = player 1, X = player 2).</summary>
        public override string ToString()
        {
            var sb = new StringBuilder();
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                    sb.Append(cells[r, c] == Player1 ? 'O' : cells[r, c] == Player2 ? 'X' : '.').Append(' ');
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}