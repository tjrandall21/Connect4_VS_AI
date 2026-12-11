using UnityEngine;
using Unity.InferenceEngine;
using Connect4.Core;




public class OpponentController : MonoBehaviour
{
    [SerializeField] ModelAsset modelAsset;
    Connect4Model model;

    void Awake()  => model = new Connect4Model(modelAsset);
    void OnDestroy() => model.Dispose();

    public int ChooseColumn(Connect4Board board, int modelSeat, out float[] q)
    {
        float[] input = Connect4Model.Encode(board.ToArray(), modelSeat);   // your encoder from step 5
        q = model.Evaluate(input);
        return Connect4Model.PickColumn(q, board.GetLegalMask());           // masks full columns
    }
}