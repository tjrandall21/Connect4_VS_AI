using System.Collections;
using Connect4.Core;
using Connect4.Replays;
using UnityEngine;
using UnityEngine.UI;

public class Board : MonoBehaviour
{
    [SerializeField] GameObject piecePrefab;
    [SerializeField] Button[] buttons;
    [Tooltip("Short pause before the AI moves so the player can follow what happened.")]
    [SerializeField] float aiMoveDelay = 0.4f;

    Piece[,] pieces = new Piece[6, 7];
    Image[,] pieceImages = new Image[6, 7];
    Outline[,] pieceOutlines = new Outline[6, 7];
    Vector3 pieceBaseScale = Vector3.one;
    bool piecesCreated;

    [Header("Last-move highlight")]
    [SerializeField] Color highlightColor = Color.white;
    [Tooltip("Outline thickness in pixels (x and y).")]
    [SerializeField] Vector2 highlightDistance = new Vector2(4f, 4f);
    [Tooltip("1 = no size change. Slightly above 1 makes the new piece pop.")]
    [SerializeField] float highlightScale = 1.1f;

    bool replayMode;
    ReplayManager replayManager;

    // ------------------------------------------------------------------ setup

    // Created on demand so it doesn't matter whether Board or GameManager runs Start first.
    void EnsurePieces()
    {
        if (piecesCreated) return;
        for (int x = 0; x < 7; x++)
        {
            for (int y = 0; y < 6; y++)
            {
                GameObject pieceObject = Instantiate(piecePrefab, transform);
                pieces[y, x] = pieceObject.GetComponent<Piece>();
                pieces[y, x].Init(new Vector2Int(x, y));
                pieceImages[y, x] = pieceObject.GetComponent<Image>();
                pieceBaseScale = pieceObject.transform.localScale;

                // Outline is switched on only for the most recently dropped piece.
                Outline outline = pieceObject.AddComponent<Outline>();
                outline.effectColor = highlightColor;
                outline.effectDistance = highlightDistance;
                outline.enabled = false;
                pieceOutlines[y, x] = outline;
            }
        }
        piecesCreated = true;
    }

    /// <summary>Called by GameManager.NewGame after the board has been reset and seats assigned.</summary>
    public void StartNewGame()
    {
        ExitReplayMode();
        StopAllCoroutines();
        EnsurePieces();

        var gm = GameManager.instance;
        Render(gm.activeBoard);

        if (gm.IsHumanTurn)
        {
            EnablePlayerInput(true);
        }
        else
        {
            EnablePlayerInput(false);
            StartCoroutine(OpponentsTurn());
        }
    }

    // ------------------------------------------------------------------ input

    public void EnablePlayerInput(bool value = true)
    {
        foreach (Button button in buttons)
        {
            // interactable (not enabled) so the button also greys out properly.
            button.interactable = value;
        }
    }

    /// <summary>Column buttons call this (kept void so it still shows up in the Button's OnClick list).</summary>
    public void TryDrop(int col)
    {
        if (replayMode) return;

        var gm = GameManager.instance;
        if (!gm.OnHumanClick(col)) return;   // illegal/full column or not the human's turn: nothing recorded

        Render(gm.activeBoard);
        EnablePlayerInput(false);
        AfterMove();
    }

    // ------------------------------------------------------------------ turns

    void AfterMove()
    {
        var gm = GameManager.instance;
        if (gm.activeBoard.IsGameOver) OnGameOver();
        else if (gm.IsHumanTurn) EnablePlayerInput(true);
        else StartCoroutine(OpponentsTurn());
    }

    IEnumerator OpponentsTurn()
    {
        yield return new WaitForSeconds(aiMoveDelay);

        var gm = GameManager.instance;
        if (!gm.ModelTurn())
        {
            Debug.LogError("AI was asked to move but it isn't the AI's turn.");
            yield break;
        }

        Render(gm.activeBoard);
        AfterMove();
    }

    public void OnGameOver()
    {
        EnablePlayerInput(false);

        var gm = GameManager.instance;
        var b = gm.activeBoard;
        if (b.Winner == 0) Debug.Log("Game over: draw");
        else Debug.Log($"Game over: Player {b.Winner} wins ({(b.Winner == gm.humanSeat ? "human" : "AI")})");
        // b.WinningCells lists the winning line if you want to highlight it.
    }

    // -------------------------------------------------------------- rendering

    void Render(Connect4Board board)
    {
        EnsurePieces();
        var gm = GameManager.instance;

        for (int x = 0; x < 7; x++)
        {
            for (int y = 0; y < 6; y++)
            {
                int v = board[y, x];
                pieceImages[y, x].color = v == 1 ? gm.p1Color
                                        : v == 2 ? gm.p2Color
                                        : gm.backgroundColor;

                // The board remembers where the last piece landed (-1 if the board is empty).
                bool isLast = y == board.LastRow && x == board.LastCol;
                pieceOutlines[y, x].enabled = isLast;
                pieces[y, x].transform.localScale = isLast ? pieceBaseScale * highlightScale : pieceBaseScale;
            }
        }
    }

    // ------------------------------------------------------------ replay mode

    /// <summary>Draw replay frames on this board and lock out player input.</summary>
    public void EnterReplayMode(ReplayManager replay)
    {
        ExitReplayMode();
        StopAllCoroutines();
        EnablePlayerInput(false);

        replayMode = true;
        replayManager = replay;
        replay.FrameChanged += OnReplayFrame;

        var frame = replay.GetFrame(replay.Cursor);   // draw the current frame right away
        if (frame != null) Render(frame.Board);
    }

    public void ExitReplayMode()
    {
        if (!replayMode) return;
        replayMode = false;
        if (replayManager != null) replayManager.FrameChanged -= OnReplayFrame;
        replayManager = null;
    }

    void OnReplayFrame(ReplayFrame frame) => Render(frame.Board);

    void OnDestroy() => ExitReplayMode();
}