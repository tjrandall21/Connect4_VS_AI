using Connect4.Core;
using Connect4.Replays;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    [SerializeField] ReplayManager replay;
    [SerializeField] Board boardView;
    [Tooltip("Optional: the replay UI panel (ReplayView + buttons). Keep it inactive during live play.")]
    [SerializeField] GameObject replayPanel;


    [SerializeField] GameObject GameEndScreen;
    [SerializeField] GameObject StartGameUI;
    [SerializeField] TextMeshProUGUI winnerLabel;
    [SerializeField] TextMeshProUGUI turnText;
    [SerializeField] TMP_Dropdown difficultySelector;

    [Tooltip("-1 = different every run. 0 or higher = reproducible seat assignment.")]
    [SerializeField] int seed = -1;

    public Color backgroundColor = Color.green;
    public Color p1Color = Color.yellow;
    public Color p2Color = Color.red;

    public static GameManager instance = null;

    public Connect4Board activeBoard = new Connect4Board();
    public OpponentController opponent;

    public enum FirstMove { Random, AiFirst, HumanFirst }

    [Tooltip("Random = a coin flip each game. AiFirst / HumanFirst force it, handy for testing and demos.")]
    public FirstMove firstMove = FirstMove.Random;

    /// <summary>Change this between games; each game locks in the value when it starts.</summary>
    public Difficulty difficulty = Difficulty.Hard;

    /// <summary>Seat (1 or 2) controlled by the AI this game. Fixed for the whole game.</summary>
    public int modelSeat { get; private set; }
    public int humanSeat => Connect4Board.Opponent(modelSeat);

    public bool IsHumanTurn => !activeBoard.IsGameOver && activeBoard.CurrentPlayer == humanSeat;
    public bool isP1 => activeBoard.CurrentPlayer == 1;   // kept for any scripts that still use it

    Difficulty gameDifficulty;
    Connect4Model model;

    void Awake()
    {
        instance = this;
        opponent = GetComponent<OpponentController>();
        if (seed >= 0) Random.InitState(seed);
    }

    void Start()
    {
        model = opponent.model;

        // Lets the recorder ask "what would the AI score here?" for the human's positions.
        replay.Evaluator = (b, seat) => model.Evaluate(Connect4Model.Encode(b.ToArray(), seat));
    }

    public void OnDifficultyChanged()
    {
        if (difficultySelector.value == 0)
        {
            firstMove = FirstMove.Random;
        }
        else if (difficultySelector.value == 1)
        {
            firstMove = FirstMove.HumanFirst;
        }
        else
        {
            firstMove = FirstMove.AiFirst;
        }
    }

    public void StartNormal()
    {
        difficulty = Difficulty.Normal;
        NewGame();
    }

    public void StartHard()
    {
        difficulty = Difficulty.Hard;
        NewGame();
    }

    /// <summary>Hook this to a "New game" button, too.</summary>
    public void NewGame()
    {
        GameEndScreen.SetActive(false);
        StartGameUI.SetActive(false);
        // Player 1 always moves first (as in training). What is random is WHICH SEAT the AI takes,
        // so the AI sometimes moves first and sometimes second.
        switch (firstMove)
        {
            case FirstMove.AiFirst:    modelSeat = 1; break;
            case FirstMove.HumanFirst: modelSeat = 2; break;
            default:                   modelSeat = Random.Range(1, 3); break;   // 1 or 2
        }
        gameDifficulty = difficulty;
        Debug.Log($"New game: AI is Player {modelSeat} and moves {(modelSeat == 1 ? "first" : "second")}, mode {gameDifficulty}");

        activeBoard.Reset();
        replay.BeginGame(modelSeat, gameDifficulty);

        if (replayPanel != null) replayPanel.SetActive(false);
        turnText.text = modelSeat == 2 ? "Your Turn" : "";
        boardView.StartNewGame();
    }

    /// <summary>Human move. Returns false (and records nothing) if it isn't legal or isn't the human's turn.</summary>
    public bool OnHumanClick(int col)
    {
        if (!IsHumanTurn || !activeBoard.IsLegal(col)) return false;

        replay.RecordHumanMove(activeBoard, col);   // BEFORE the piece drops
        activeBoard.TryDrop(col);
        turnText.text = "";
        CheckEnd();
        return true;
    }

    /// <summary>AI move. Returns false if it isn't the AI's turn.</summary>
    public bool ModelTurn()
    {
        if (activeBoard.IsGameOver || activeBoard.CurrentPlayer != modelSeat) return false;

        float[] q = model.Evaluate(Connect4Model.Encode(activeBoard.ToArray(), modelSeat));
        MoveDecision d = OpponentPolicy.Choose(activeBoard, q, gameDifficulty);

        replay.RecordModelMove(activeBoard, q, d);  // BEFORE the piece drops
        activeBoard.TryDrop(d.Column);
        turnText.text = "Your Turn";
        CheckEnd();
        return true;
    }

    void CheckEnd()
    {
        if (activeBoard.IsGameOver)
        {
            turnText.text = "";
            string text = "";
            replay.EndGame(activeBoard);
            GameEndScreen.SetActive(true);
            StartGameUI.SetActive(true);
            if (activeBoard.Winner == humanSeat)
            {
                text = "You Win!";
            }
            else if (activeBoard.IsDraw)
            {
                text = "Draw!";
            }
            else
            {
                text = "You Lose";
            }
            winnerLabel.text = text;
        }
    }

    // ------------------------------------------------------------------ replay

    /// <summary>Hook to a "Watch replay" button (shown after a game ends).</summary>
    public void ShowReplay()
    {
        if (replay.Replay == null) return;
        GameEndScreen.SetActive(false);
        if (replayPanel != null) replayPanel.SetActive(true);   // ReplayView renders the current frame when enabled
        boardView.EnterReplayMode(replay);
    }

    /// <summary>Hook to a "Close replay" button. Starts a fresh game.</summary>
    public void CloseReplay() => NewGame();
}