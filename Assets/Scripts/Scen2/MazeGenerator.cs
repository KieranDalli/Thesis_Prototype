using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class MazeGenerator : MonoBehaviour
{
    [SerializeField]
    private MazeCell _mazeCellPrefab;

    [SerializeField]
    private int _mazeWidth;

    [SerializeField]
    private int _mazeDepth;
    [SerializeField]
    private GameObject aiPrefab; 
    [SerializeField]
    private GameObject goalPrefab; 


    private MazeCell[,] _mazeGrid;
    private Vector3 aiStartPoint;
    private Vector3 goalPoint;


    void Start()
    {
        _mazeGrid = new MazeCell[_mazeWidth, _mazeDepth];
        for (int x = 0; x < _mazeWidth; x++)
        {
            for (int z = 0; z < _mazeDepth; z++)
            {
                _mazeGrid[x, z] = Instantiate(_mazeCellPrefab, new Vector3(x, 0, z), Quaternion.identity);
            }
        }
        GenerateMaze(null, _mazeGrid[0, 0]);
        StartCoroutine(ChangeMazeLayout());
        InitializeSpawnPoints(); // Set spawn points after the maze is generated
    }


    void InitializeSpawnPoints()
    {
        // Get a random location for the AI start point
        int aiX = Random.Range(0, _mazeWidth);
        int aiZ = Random.Range(0, _mazeDepth);
        aiStartPoint = new Vector3(aiX, 0, aiZ);
        GameObject aiInstance = Instantiate(aiPrefab, aiStartPoint, Quaternion.identity);
        aiInstance.name = "AI"; // Optional: Name the instance for easier identification

        // Get a random location for the Goal, ensuring it is different from the AI start point
        int goalX, goalZ;
        do
        {
            goalX = Random.Range(0, _mazeWidth);
            goalZ = Random.Range(0, _mazeDepth);
        } while (goalX == aiX && goalZ == aiZ); // Ensure the goal is not at the AI start position

        goalPoint = new Vector3(goalX, 0, goalZ);
        GameObject goalInstance = Instantiate(goalPrefab, goalPoint, Quaternion.identity);
        goalInstance.name = "Goal"; // Optional: Name the instance for easier identification
    }



    IEnumerator ChangeMazeLayout()
    {
        while (true)
        {
            yield return new WaitForSeconds(0.3f); // Change layout every 5 seconds
            ModifyMazeRandomly();
        }
    }

    void ModifyMazeRandomly()
    {
        // Randomly select a number of walls to toggle within the inner cells
        int changes = Random.Range(1, 5); // Adjust number of changes per interval as needed
        for (int i = 0; i < changes; i++)
        {
            // Ensure x and z are within the inner bounds of the maze grid
            int x = Random.Range(1, _mazeWidth - 1);
            int z = Random.Range(1, _mazeDepth - 1);
            ToggleRandomWall(_mazeGrid[x, z]);
        }
    }


    void ToggleRandomWall(MazeCell cell)
    {
        int x = (int)cell.transform.position.x;
        int z = (int)cell.transform.position.z;

        // Select a wall randomly (0: left, 1: right, 2: front, 3: back)
        List<int> possibleWalls = new List<int>();
        if (x > 1) possibleWalls.Add(0); // Left wall, check not first column
        if (x < _mazeWidth - 2) possibleWalls.Add(1); // Right wall, check not last column
        if (z > 1) possibleWalls.Add(2); // Front wall, check not first row
        if (z < _mazeDepth - 2) possibleWalls.Add(3); // Back wall, check not last row

        if (possibleWalls.Count > 0)
        {
            int wallToToggle = possibleWalls[Random.Range(0, possibleWalls.Count)];
            switch (wallToToggle)
            {
                case 0:
                    cell.ToggleLeftWall();
                    break;
                case 1:
                    cell.ToggleRightWall();
                    break;
                case 2:
                    cell.ToggleFrontWall();
                    break;
                case 3:
                    cell.ToggleBackWall();
                    break;
            }
        }
    }



    private void GenerateMaze(MazeCell previousCell, MazeCell currentCell)
    {
        currentCell.Visit();
        ClearWalls(previousCell, currentCell);

        MazeCell nextCell;

        do
        {
            nextCell = GetNextUnvisitedCell(currentCell);

            if (nextCell != null)
            {
                GenerateMaze(currentCell, nextCell);
            }
        } while (nextCell != null);
    }

    private MazeCell GetNextUnvisitedCell(MazeCell currentCell)
    {
        var unvisitedCells = GetUnvisitedCells(currentCell);

        return unvisitedCells.OrderBy(_ => Random.Range(1, 10)).FirstOrDefault();
    }

    private IEnumerable<MazeCell> GetUnvisitedCells(MazeCell currentCell)
    {
        int x = (int)currentCell.transform.position.x;
        int z = (int)currentCell.transform.position.z;

        if (x + 1 < _mazeWidth)
        {
            var cellToRight = _mazeGrid[x + 1, z];

            if (cellToRight.IsVisited == false)
            {
                yield return cellToRight;
            }
        }

        if (x - 1 >= 0)
        {
            var cellToLeft = _mazeGrid[x - 1, z];

            if (cellToLeft.IsVisited == false)
            {
                yield return cellToLeft;
            }
        }

        if (z + 1 < _mazeDepth)
        {
            var cellToFront = _mazeGrid[x, z + 1];

            if (cellToFront.IsVisited == false)
            {
                yield return cellToFront;
            }
        }

        if (z - 1 >= 0)
        {
            var cellToBack = _mazeGrid[x, z - 1];

            if (cellToBack.IsVisited == false)
            {
                yield return cellToBack;
            }
        }
    }

    private void ClearWalls(MazeCell previousCell, MazeCell currentCell)
    {
        if (previousCell == null)
        {
            return;
        }

        if (previousCell.transform.position.x < currentCell.transform.position.x)
        {
            previousCell.ClearRightWall();
            currentCell.ClearLeftWall();
            return;
        }

        if (previousCell.transform.position.x > currentCell.transform.position.x)
        {
            previousCell.ClearLeftWall();
            currentCell.ClearRightWall();
            return;
        }

        if (previousCell.transform.position.z < currentCell.transform.position.z)
        {
            previousCell.ClearFrontWall();
            currentCell.ClearBackWall();
            return;
        }

        if (previousCell.transform.position.z > currentCell.transform.position.z)
        {
            previousCell.ClearBackWall();
            currentCell.ClearFrontWall();
            return;
        }
    }

}
