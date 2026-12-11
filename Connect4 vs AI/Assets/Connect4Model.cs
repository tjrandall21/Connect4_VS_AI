using System;
using Unity.InferenceEngine;

public sealed class Connect4Model : IDisposable
{
    readonly Worker worker;

    public Connect4Model(ModelAsset asset)
    {
        var model = ModelLoader.Load(asset);
        worker = new Worker(model, BackendType.CPU);   // CPU is plenty for this small net
    }

    /// board: 42 floats, row-major, row 0 = top, model's pieces = 1, opponent = 2
    public float[] Evaluate(float[] board)
    {
        using var input = new Tensor<float>(new TensorShape(1, 1, 6, 7), board);
        worker.Schedule(input);
        var output = worker.PeekOutput() as Tensor<float>;   // owned by the worker; don't dispose
        using var cpu = output.ReadbackAndClone();            // blocking CPU copy
        return cpu.DownloadToArray();                         // 7 Q-values
    }

    public void Dispose() => worker.Dispose();


    // board[r,c]: r=0 is the TOP row; 0 empty, 1/2 = seat colours
    public static float[] Encode(int[,] board, int modelSeat)
    {
        var x = new float[6 * 7];                       // row-major [1,1,6,7]
        for (int r = 0; r < 6; r++)
            for (int c = 0; c < 7; c++)
            {
                int v = board[r, c];
                x[r * 7 + c] = v == 0 ? 0f : (v == modelSeat ? 1f : 2f);
            }
        return x;
    }

    public static int PickColumn(float[] q, bool[] legal)
    {
        int best = -1; float bestQ = float.NegativeInfinity;
        for (int c = 0; c < 7; c++)
            if (legal[c] && q[c] > bestQ) { bestQ = q[c]; best = c; }
        return best;
    }
}

