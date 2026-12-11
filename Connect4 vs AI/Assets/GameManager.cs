using Connect4.Core;
using UnityEngine;

public class GameManager : MonoBehaviour
{
    public Color backgroundColor = Color.green;
    public Color p1Color = Color.yellow;
    public Color p2Color = Color.red;

    public bool isP1 {get{return activeBoard.CurrentPlayer==1;}}

    public static GameManager instance = null;

    public Connect4Board activeBoard = new Connect4Board();

    void Awake()
    {
        instance = this;
    }
}
