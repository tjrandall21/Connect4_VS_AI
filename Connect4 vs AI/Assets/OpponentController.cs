using UnityEngine;
using Unity.InferenceEngine;
using Connect4.Core;




public class OpponentController : MonoBehaviour
{
    [SerializeField] ModelAsset modelAsset;
    public Connect4Model model;

    public Difficulty difficulty = Difficulty.Hard; 

    void Awake()  => model = new Connect4Model(modelAsset);
    void OnDestroy() => model.Dispose();

    public MoveDecision Decide(Connect4Board board, int modelSeat, out float[] q)
    {
        q = model.Evaluate(Connect4Model.Encode(board.ToArray(), modelSeat));
        return OpponentPolicy.Choose(board, q, difficulty);   // board.CurrentPlayer must be the model's seat
    }
}