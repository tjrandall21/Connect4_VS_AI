using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

using Connect4.Core;

namespace Connect4.Tests
{
    // Matches the JSON written by make_golden.py. Public fields only (JsonUtility).
    [Serializable]
    public class GoldenCase
    {
        public int[] board;     // 42 ints, game coordinates (1 = Player 1, 2 = Player 2), row 0 = top
        public int seat;        // the seat the model is playing
        public float[] input;   // the exact model input Python built for that board and seat
        public float[] q;       // the 7 Q-values PyTorch produced for that input
    }

    [Serializable]
    public class GoldenFile
    {
        public GoldenCase[] items;
    }

    /// <summary>
    /// Proves that Unity reproduces the PyTorch model:
    ///   1. the board encoder builds the same input as the Python reference,
    ///   2. the imported ONNX model gives the same scores as PyTorch,
    ///   3. both together (encode, then run) still match, and
    ///   4. the legal-move masking picks the right column from those scores.
    /// </summary>
    public class ModelParityTests
    {
        const string ModelPath = "Assets/Models/connect4_dqn.onnx";
        const string GoldenPath = "Assets/Tests/golden.json";
        const float Tolerance = 1e-4f;

        GoldenFile golden;
        Connect4Model model;

        [OneTimeSetUp]
        public void LoadModelAndVectors()
        {
            var asset = AssetDatabase.LoadAssetAtPath<Unity.InferenceEngine.ModelAsset>(ModelPath);
            Assert.IsNotNull(asset, $"Model not found or not imported at {ModelPath}");

            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(GoldenPath);
            Assert.IsNotNull(json, $"Golden vectors not found at {GoldenPath}. Run make_golden.py and copy golden.json there.");

            golden = JsonUtility.FromJson<GoldenFile>(json.text);
            Assert.IsNotNull(golden, "golden.json could not be parsed");
            Assert.IsNotNull(golden.items, "golden.json has no \"items\" array");
            Assert.Greater(golden.items.Length, 0, "golden.json contains no cases");

            model = new Connect4Model(asset);
        }

        [OneTimeTearDown]
        public void Cleanup()
        {
            model?.Dispose();
        }

        // ---------------------------------------------------------------- encoder

        [Test]
        public void Encoder_MatchesPythonInput_Exactly()
        {
            for (int n = 0; n < golden.items.Length; n++)
            {
                var c = golden.items[n];
                float[] got = Connect4Model.Encode(To2D(c.board), c.seat);

                Assert.AreEqual(c.input.Length, got.Length, $"case {n}: input length");
                for (int i = 0; i < got.Length; i++)
                    Assert.AreEqual(c.input[i], got[i], 0f,
                        $"case {n} (seat {c.seat}): input differs at index {i} (row {i / 7}, column {i % 7})");
            }
        }

        [Test]
        public void SeatTwo_EncodesAsTheColourSwapOfSeatOne()
        {
            for (int n = 0; n < golden.items.Length; n++)
            {
                int[,] board = To2D(golden.items[n].board);
                float[] asSeat1 = Connect4Model.Encode(board, 1);
                float[] swappedAsSeat2 = Connect4Model.Encode(SwapColours(board), 2);
                CollectionAssert.AreEqual(asSeat1, swappedAsSeat2, $"case {n}");
            }
        }

        // ------------------------------------------------------------------ model

        [Test]
        public void Model_MatchesPyTorch_OnPythonInputs()
        {
            // Isolates the ONNX import and inference: feed the exact input Python used.
            float worst = 0f;
            for (int n = 0; n < golden.items.Length; n++)
            {
                var c = golden.items[n];
                float[] q = model.Evaluate(c.input);
                worst = Mathf.Max(worst, AssertClose(c.q, q, n));
            }
            Debug.Log($"Model parity: largest difference across {golden.items.Length} cases = {worst:E2}");
        }

        [Test]
        public void EndToEnd_EncodeThenEvaluate_MatchesPyTorch()
        {
            float worst = 0f;
            for (int n = 0; n < golden.items.Length; n++)
            {
                var c = golden.items[n];
                float[] input = Connect4Model.Encode(To2D(c.board), c.seat);
                float[] q = model.Evaluate(input);
                worst = Mathf.Max(worst, AssertClose(c.q, q, n));
            }
            Debug.Log($"End-to-end parity: largest difference across {golden.items.Length} cases = {worst:E2}");
        }

        // ------------------------------------------------------- legal-move masking

        [Test]
        public void NormalMode_PicksBestLegalColumn_FromGoldenScores()
        {
            int topWasFull = 0;
            for (int n = 0; n < golden.items.Length; n++)
            {
                var c = golden.items[n];
                var board = Connect4Board.FromArray(To2D(c.board), c.seat);
                bool[] legal = board.GetLegalMask();

                int unmaskedTop = 0, expected = -1;
                for (int col = 0; col < Connect4Board.Cols; col++)
                {
                    if (c.q[col] > c.q[unmaskedTop]) unmaskedTop = col;
                    if (legal[col] && (expected < 0 || c.q[col] > c.q[expected])) expected = col;
                }
                if (!legal[unmaskedTop]) topWasFull++;

                MoveDecision d = OpponentPolicy.Choose(board, c.q, Difficulty.Normal);
                Assert.IsTrue(legal[d.Column], $"case {n}: chose illegal column {d.Column}");
                Assert.AreEqual(expected, d.Column, $"case {n}: wrong masked choice");
                Assert.AreEqual(unmaskedTop, d.ModelTopColumn, $"case {n}: unmasked top column");
            }

            Debug.Log($"{topWasFull} of {golden.items.Length} golden cases had a full column as the model's top score (masking was exercised).");
            if (topWasFull == 0)
                Debug.LogWarning("No golden case had a full column as the top score, so the blocked-move path wasn't exercised. " +
                                 "Use a position from blocked_move_examples.json for a dedicated test.");
        }

        // ---------------------------------------------------------------- helpers

        static float AssertClose(float[] expected, float[] actual, int caseIndex)
        {
            Assert.AreEqual(expected.Length, actual.Length, $"case {caseIndex}: output length");
            float worst = 0f;
            for (int i = 0; i < expected.Length; i++)
            {
                float diff = Mathf.Abs(expected[i] - actual[i]);
                worst = Mathf.Max(worst, diff);
                Assert.LessOrEqual(diff, Tolerance,
                    $"case {caseIndex}: column {i} expected {expected[i]:F6} but Unity gave {actual[i]:F6}");
            }
            return worst;
        }

        static int[,] To2D(int[] flat)
        {
            var b = new int[Connect4Board.Rows, Connect4Board.Cols];
            for (int r = 0; r < Connect4Board.Rows; r++)
                for (int c = 0; c < Connect4Board.Cols; c++)
                    b[r, c] = flat[r * Connect4Board.Cols + c];
            return b;
        }

        static int[,] SwapColours(int[,] board)
        {
            var swapped = new int[Connect4Board.Rows, Connect4Board.Cols];
            for (int r = 0; r < Connect4Board.Rows; r++)
                for (int c = 0; c < Connect4Board.Cols; c++)
                    swapped[r, c] = board[r, c] == 0 ? 0 : 3 - board[r, c];
            return swapped;
        }
    }
}
