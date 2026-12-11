using Connect4.Core;
using UnityEngine;
using UnityEngine.UI;

public class Board : MonoBehaviour
{

    [SerializeField] GameObject piecePrefab;

    [SerializeField] Button[] buttons;
    
    Piece[,] pieces = new Piece[6,7];
    
    void Start()
    {
        for (int x = 0; x < 7; x++)
        {
            for (int y = 0; y < 6; y++)
            {
                GameObject pieceObject = Instantiate(piecePrefab,transform);
                pieces[y,x] = pieceObject.GetComponent<Piece>();
                pieces[y,x].Init(new Vector2Int(x,y));
            }
        }
        EnablePlayerInput();
    }

    public void EnablePlayerInput(bool value = true)
    {
        foreach (Button button in buttons)
        {
            button.GetComponent<Image>().color = GameManager.instance.isP1? GameManager.instance.p1Color : GameManager.instance.p2Color;
            button.enabled = value;
        }
    }


    void LoadFromBoardState(Connect4Board board)
    {
        int[,] boardState = board.ToArray();
        for (int x = 0; x < 7; x++)
        {
            for (int y = 0; y < 6; y++)
            {
                Color pieceColor = GameManager.instance.backgroundColor;
                if (boardState[y,x] == 1)
                {
                    pieceColor = GameManager.instance.p1Color;
                }
                else if (boardState[y,x] == 2)
                {
                    pieceColor = GameManager.instance.p2Color;
                }
                pieces[y,x].GetComponent<Image>().color = pieceColor;
            }
        }
    }

    public void TryDrop(int col)
    {
        if (GameManager.instance.activeBoard.TryDrop(col))
        {
            LoadFromBoardState(GameManager.instance.activeBoard);
            EnablePlayerInput();
        }
    }

}
