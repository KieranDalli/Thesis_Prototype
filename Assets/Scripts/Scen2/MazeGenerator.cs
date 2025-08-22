using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Pathfinding;

public class MazeGenerator : MonoBehaviour
{
    [SerializeField] private MazeCell _mazeCellPrefab;
    [SerializeField] private int _mazeWidth;
    [SerializeField] private int _mazeDepth;

    // Drag your existing scene objects (from the Hierarchy) here
    [SerializeField] private GameObject aiObject;
    [SerializeField] private GameObject goalObject;

    // Regeneration loop settings
    [SerializeField, Min(0f)] private float _regenerationDelay = 5f;

    // A* scanning settings
    [SerializeField, Min(0f)] private float _scanDelay = 0.05f;    // <- tiny delay you asked for
    [SerializeField] private bool _scanAsync = true;               // spread scan work across frames
    [SerializeField] private bool _fitGridToMaze = true;           // auto-size GridGraph to maze
    [SerializeField, Min(0.01f)] private float _gridNodeSize = 1f; // world units per node

    private GameObject aiInstance;
    private GameObject goalInstance;

    private MazeCell[,] _mazeGrid;
    private Vector3 aiStartPoint;
    private Vector3 goalPoint;
    private bool _spawnPointsBound = false;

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
        InitializeSpawnPoints();

        // Manual scan at startup (after everything is spawned)
        ForceAstarRescan();

        if (_regenerationDelay > 0f)
            StartCoroutine(RegenerateMazeLayout());
    }

    void InitializeSpawnPoints()
    {
        if (!_spawnPointsBound)
        {
            if (aiObject == null || goalObject == null)
            {
                Debug.LogError("Assign AI Object and Goal Object (scene instances) in the inspector.");
                return;
            }
            aiInstance = aiObject;
            goalInstance = goalObject;
            _spawnPointsBound = true;
        }

        // Random AI
        int aiX = Random.Range(0, _mazeWidth);
        int aiZ = Random.Range(0, _mazeDepth);
        float aiY = aiInstance != null ? aiInstance.transform.position.y : 0f;
        aiStartPoint = new Vector3(aiX, aiY, aiZ);
        aiInstance.transform.SetPositionAndRotation(aiStartPoint, aiInstance.transform.rotation);
        aiInstance.name = "AI";

        // Random Goal (not same as AI)
        int goalX, goalZ;
        do { goalX = Random.Range(0, _mazeWidth); goalZ = Random.Range(0, _mazeDepth); }
        while (goalX == aiX && goalZ == aiZ);

        float goalY = goalInstance != null ? goalInstance.transform.position.y : 0f;
        goalPoint = new Vector3(goalX, goalY, goalZ);
        goalInstance.transform.SetPositionAndRotation(goalPoint, goalInstance.transform.rotation);
        goalInstance.name = "Goal";
    }

    IEnumerator RegenerateMazeLayout()
    {
        while (true)
        {
            yield return new WaitForSeconds(_regenerationDelay);

            foreach (var cell in _mazeGrid)
                cell.ResetCell();

            GenerateMaze(null, _mazeGrid[0, 0]);
            InitializeSpawnPoints();
            yield return new WaitForSeconds(_scanDelay);
            ForceAstarRescan();
        }
    }

    // --- A* Scan Helper ---
    private void ForceAstarRescan()
    {
        Physics.SyncTransforms();
        if (AstarPath.active != null) AstarPath.active.Scan();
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
                GenerateMaze(currentCell, nextCell);
        }
        while (nextCell != null);
    }

    private MazeCell GetNextUnvisitedCell(MazeCell currentCell)
    {
        var unvisited = GetUnvisitedCells(currentCell);
        return unvisited.OrderBy(_ => Random.Range(1, 10)).FirstOrDefault();
    }

    private IEnumerable<MazeCell> GetUnvisitedCells(MazeCell currentCell)
    {
        int x = (int)currentCell.transform.position.x;
        int z = (int)currentCell.transform.position.z;

        if (x + 1 < _mazeWidth && !_mazeGrid[x + 1, z].IsVisited) yield return _mazeGrid[x + 1, z];
        if (x - 1 >= 0 && !_mazeGrid[x - 1, z].IsVisited) yield return _mazeGrid[x - 1, z];
        if (z + 1 < _mazeDepth && !_mazeGrid[x, z + 1].IsVisited) yield return _mazeGrid[x, z + 1];
        if (z - 1 >= 0 && !_mazeGrid[x, z - 1].IsVisited) yield return _mazeGrid[x, z - 1];
    }

    private void ClearWalls(MazeCell previousCell, MazeCell currentCell)
    {
        if (previousCell == null) return;

        if (previousCell.transform.position.x < currentCell.transform.position.x)
        { previousCell.ClearRightWall(); currentCell.ClearLeftWall(); return; }

        if (previousCell.transform.position.x > currentCell.transform.position.x)
        { previousCell.ClearLeftWall(); currentCell.ClearRightWall(); return; }

        if (previousCell.transform.position.z < currentCell.transform.position.z)
        { previousCell.ClearFrontWall(); currentCell.ClearBackWall(); return; }

        if (previousCell.transform.position.z > currentCell.transform.position.z)
        { previousCell.ClearBackWall(); currentCell.ClearFrontWall(); return; }
    }
}
