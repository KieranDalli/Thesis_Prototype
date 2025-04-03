using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MazeCell : MonoBehaviour
{
    [SerializeField]
    private GameObject _leftWall;

    [SerializeField]
    private GameObject _rightWall;

    [SerializeField]
    private GameObject _frontWall;

    [SerializeField]
    private GameObject _backWall;

    [SerializeField]
    private GameObject _unvisitedBlock;

    public bool IsVisited { get; private set; }

    public void Visit()
    {
        IsVisited = true;
        _unvisitedBlock.SetActive(false);
    }

    public void ResetCell()
    {
        IsVisited = false;

        // Re-enable all walls
        _leftWall?.SetActive(true);
        _rightWall?.SetActive(true);
        _frontWall?.SetActive(true);
        _backWall?.SetActive(true);

        // Re-enable the unvisited block
        _unvisitedBlock?.SetActive(true);
    }

    public void ClearLeftWall()
    {
        _leftWall.SetActive(false);
    }

    public void ClearRightWall()
    {
        _rightWall.SetActive(false);
    }

    public void ClearFrontWall()
    {
        _frontWall.SetActive(false);
    }

    public void ClearBackWall()
    {
        _backWall.SetActive(false);
    }

    public void ToggleLeftWall()
    {
        _leftWall.SetActive(!_leftWall.activeSelf);
    }

    public void ToggleRightWall()
    {
        _rightWall.SetActive(!_rightWall.activeSelf);
    }

    public void ToggleFrontWall()
    {
        _frontWall.SetActive(!_frontWall.activeSelf);
    }

    public void ToggleBackWall()
    {
        _backWall.SetActive(!_backWall.activeSelf);
    }


}
