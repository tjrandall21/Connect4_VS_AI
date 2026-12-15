using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

public class Piece : MonoBehaviour
{

    public void Init(Vector2Int pos)
    {
        pos.y = 5-pos.y;
        RectTransform rect =  transform as RectTransform;
        Vector2 anchor = new Vector2(pos.x/6f,pos.y/5f);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        GetComponent<Image>().color = GameManager.instance.backgroundColor;
    }

    public void Fill(bool isP1)
    {
        if (isP1)
        {
            GetComponent<Image>().color = GameManager.instance.p1Color;
        }
        else
        {
            GetComponent<Image>().color = GameManager.instance.p2Color;
        }
    }
}
