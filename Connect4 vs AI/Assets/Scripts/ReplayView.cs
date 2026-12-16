using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Connect4.Core;

namespace Connect4.Replays
{
    /// <summary>
    /// Shows the 7 per-column scores, which columns were blocked (full), whether the rule
    /// checks overrode the model, and how a human move compares with the AI's pick.
    ///
    /// Setup: 7 bar Images (Image Type = Filled, Fill Method = Vertical, Origin = Bottom),
    /// 7 TMP labels, and one or two TMP text boxes. Assign them in the Inspector.
    /// Display columns are 1-based; stored data is 0-based.
    /// </summary>
    public class ReplayView : MonoBehaviour
    {
        [SerializeField] ReplayManager manager;

        [Header("Per-column bars (left to right = columns 1-7)")]
        [SerializeField] Image[] barFills = new Image[7];
        [SerializeField] TMP_Text[] valueLabels = new TMP_Text[7];

        [Header("Text boxes")]
        [SerializeField] TMP_Text infoText;
        [SerializeField] TMP_Text summaryText;

        [Header("Optional: autoplay button label")]
        [SerializeField] TMP_Text autoplayLabel;
        [SerializeField] string autoplayText = "Autoplay";
        [SerializeField] string pauseText = "Pause";

        [Header("Colours")]
        [SerializeField] Color normalColor  = new Color(0.30f, 0.55f, 0.95f);
        [SerializeField] Color chosenColor  = new Color(0.20f, 0.75f, 0.35f);
        [SerializeField] Color aiPickColor  = new Color(0.95f, 0.60f, 0.15f);
        [SerializeField] Color blockedColor = new Color(0.55f, 0.55f, 0.55f);

        void OnEnable()
        {
            if (manager == null) return;
            manager.FrameChanged += Render;
            manager.ReplayLoaded += OnReplayLoaded;
            manager.PlayingChanged += OnPlayingChanged;
            OnPlayingChanged(manager.IsPlaying);
            if (manager.Replay != null)
            {
                OnReplayLoaded(manager.Replay);
                var f = manager.GetFrame(manager.Cursor);
                if (f != null) Render(f);
            }
        }

        void OnDisable()
        {
            if (manager == null) return;
            manager.FrameChanged -= Render;
            manager.ReplayLoaded -= OnReplayLoaded;
            manager.PlayingChanged -= OnPlayingChanged;
        }

        void OnPlayingChanged(bool playing)
        {
            if (autoplayLabel != null) autoplayLabel.text = playing ? pauseText : autoplayText;
        }

        // ------------------------------------------------------------------ summary

        void OnReplayLoaded(GameReplay replay)
        {
            if (summaryText == null) return;
            var s = manager.Summary;
            if (s == null || s.comparedMoves == 0)
            {
                summaryText.text = "No scored human moves in this replay.";
                return;
            }
            summaryText.text =
                $"Human moves: {s.humanMoves}\nMatched AI: {s.matches}/{s.comparedMoves} ({s.MatchRate * 100f:0}%)\n" +
                $"Average score gap vs. model's best legal move: {s.avgGap:0.00}\n" +
                $"Missed wins: {s.missedWins}\nMissed blocks: {s.missedBlocks}\n" +
                $"AI mode used: {replay.difficulty}";
        }

        // ------------------------------------------------------------------- frame

        void Render(ReplayFrame f)
        {
            var m = f.Move;
            if (m == null || !m.HasScores)
            {
                ClearBars();
                if (infoText != null) infoText.text = Describe(f);
                return;
            }

            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            foreach (float v in m.q) { if (v < min) min = v; if (v > max) max = v; }

            for (int c = 0; c < Connect4Board.Cols; c++)
            {
                bool blocked = !m.legal[c];
                bool chosen = c == m.column;
                bool aiPick = c == m.aiColumn && !chosen;

                // Bar height is scaled within this position only; the number is the real score.
                float t = max > min ? Mathf.InverseLerp(min, max, m.q[c]) : 0.5f;

                if (c < barFills.Length && barFills[c] != null)
                {
                    barFills[c].fillAmount = Mathf.Lerp(0.08f, 1f, t);
                    barFills[c].color = blocked ? blockedColor
                                      : chosen ? chosenColor
                                      : aiPick ? aiPickColor
                                      : normalColor;
                }

                if (c < valueLabels.Length && valueLabels[c] != null)
                {
                    var sb = new StringBuilder(m.q[c].ToString("0.00"));
                    if (blocked) sb.Append("\nFULL");
                    if (c == m.modelTopColumn) sb.Append("\nTOP");
                    if (chosen) sb.Append("\nPLAYED");
                    if (aiPick) sb.Append(m.byModel ? "\nMODEL" : "\nAI");
                    valueLabels[c].text = sb.ToString();
                }
            }

            if (infoText != null) infoText.text = Describe(f);
        }

        void ClearBars()
        {
            for (int c = 0; c < Connect4Board.Cols; c++)
            {
                if (c < barFills.Length && barFills[c] != null) barFills[c].fillAmount = 0f;
                if (c < valueLabels.Length && valueLabels[c] != null) valueLabels[c].text = "";
            }
        }

        // -------------------------------------------------------------------- text

        string Describe(ReplayFrame f)
        {
            if (f.IsFinal)
            {
                string result = f.Winner == 0 ? "Draw" : $"Player {f.Winner} wins";
                return $"Final position ({f.Total} moves): {result}";
            }

            var m = f.Move;
            var mode = manager.Replay.difficulty;
            var sb = new StringBuilder();
            sb.AppendLine($"Move {m.moveNumber}/{f.Total}  -  Player {m.player} ({(m.byModel ? "AI" : "Human")})");

            if (!m.HasScores)
            {
                sb.AppendLine($"Played column {m.column + 1} (no model scores recorded)");
                return sb.ToString();
            }

            if (m.byModel) DescribeModelMove(sb, m, mode);
            else DescribeHumanMove(sb, m, mode);
            return sb.ToString();
        }

        static void DescribeModelMove(StringBuilder sb, MoveRecord m, Difficulty mode)
        {
            sb.AppendLine($"Played column {m.column + 1}");
            sb.Append($"Model's highest score: column {m.modelTopColumn + 1}");
            sb.AppendLine(m.TopChoiceWasBlocked ? " (column is full, so it was blocked)" : "");
            if (m.modelLegalColumn != m.modelTopColumn)
                sb.AppendLine($"Model's best legal column: {m.modelLegalColumn + 1}");

            if (mode == Difficulty.Normal)
            {
                sb.AppendLine("Rule checks: off (Normal mode)");
            }
            else if (!m.RuleTriggered)
            {
                sb.AppendLine("Rule checks: none triggered, model's choice stood");
            }
            else
            {
                sb.Append($"Rule check triggered: {ReasonText(m.aiReason)}");
                sb.AppendLine(m.ChangedModelChoice
                    ? $" - changed the model's pick from column {m.modelLegalColumn + 1}"
                    : " - agreed with the model's pick");
            }
        }

        static void DescribeHumanMove(StringBuilder sb, MoveRecord m, Difficulty mode)
        {
            sb.AppendLine($"You played column {m.column + 1}:");
            sb.AppendLine($"The model ranks it {m.chosenRank} of {m.LegalCount} legal (score {m.chosenQ:0.00})");
            sb.AppendLine($"");
            sb.AppendLine($"AI would play column {m.aiColumn + 1} (score {m.q[m.aiColumn]:0.00}): {ReasonText(m.aiReason)}");
            sb.AppendLine(m.MatchedAI
                ? "Match: yes"
                : $"Match: no  (score gap vs. model's best legal move: {m.QGap:0.00})");
            if (m.missedWin) sb.AppendLine("You had an immediate win available.");
            if (m.missedBlock) sb.AppendLine("The opponent threatened an immediate win that wasn't blocked.");
            // if (mode == Difficulty.Normal)
            //     sb.AppendLine("(AI pick = model's best legal move; rule checks off)");
        }

        static string ReasonText(MoveReason r)
        {
            switch (r)
            {
                case MoveReason.WinNow:            return "immediate win";
                case MoveReason.BlockOpponentWin:  return "blocking an immediate opponent win";
                case MoveReason.AvoidBlunder:      return "avoiding a move that loses at once";
                case MoveReason.BlockBottomRowTrap:return "stopping an open three on the bottom row";
                default:                           return "model's best legal move";
            }
        }
    }
}