using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Pathfinding;

public class MazeGenerator : MonoBehaviour
{
    [SerializeField] private MazeCell _mazeCellPrefab;
    [SerializeField] private int _mazeWidth = 8;
    [SerializeField] private int _mazeDepth = 8;

    // Drag the AI and Goal that belong to THIS area (children of this GameObject)
    [SerializeField] private GameObject aiObject;
    [SerializeField] private GameObject goalObject;

    // Regeneration loop settings (set to 0 for training)
    [SerializeField, Min(0f)] private float _regenerationDelay = 5f;

    // A* (optional; disable during RL training if you have multiple areas)
    [SerializeField, Min(0f)] private float _scanDelay = 0.05f;

    private GameObject aiInstance;
    private GameObject goalInstance;

    private MazeCell[,] _mazeGrid;
    private bool _spawnPointsBound = false;

    public bool AutoRegenerationEnabled => _regenerationDelay > 0f;

    void Start()
    {
        _mazeGrid = new MazeCell[_mazeWidth, _mazeDepth];

        // --- Build cells as CHILDREN and position by LOCAL coordinates ---
        for (int x = 0; x < _mazeWidth; x++)
        {
            for (int z = 0; z < _mazeDepth; z++)
            {
                var cell = Instantiate(_mazeCellPrefab, transform);   // parent to this area
                cell.transform.localPosition = new Vector3(x, 0f, z); // LOCAL, not world
                _mazeGrid[x, z] = cell;
            }
        }

        GenerateMaze(null, _mazeGrid[0, 0]);
        InitializeSpawnPoints();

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
                Debug.LogError("[MazeGenerator] Assign AI Object and Goal Object (scene children) in the inspector.");
                return;
            }

            aiInstance = aiObject;
            goalInstance = goalObject;

            // Ensure they live under THIS area so parallel copies don't fight
            if (aiInstance.transform.parent != transform) aiInstance.transform.SetParent(transform, true);
            if (goalInstance.transform.parent != transform) goalInstance.transform.SetParent(transform, true);

            _spawnPointsBound = true;
        }

        // Random local positions (grid-aligned)
        int aiX = Random.Range(0, _mazeWidth);
        int aiZ = Random.Range(0, _mazeDepth);
        int goalX, goalZ;
        do { goalX = Random.Range(0, _mazeWidth); goalZ = Random.Range(0, _mazeDepth); }
        while (goalX == aiX && goalZ == aiZ);

        float aiY = aiInstance.transform.localPosition.y;
        float goalY = goalInstance.transform.localPosition.y;

        aiInstance.transform.localPosition = new Vector3(aiX, aiY, aiZ);
        goalInstance.transform.localPosition = new Vector3(goalX, goalY, goalZ);

        aiInstance.name = "AI";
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

    public (int, int) GetMazeSize() => (_mazeWidth, _mazeDepth);
    public Transform GetGoalTransform() => goalInstance != null ? goalInstance.transform : null;

    // Call at episode start (set _regenerationDelay = 0 for training)
    public void RegenerateOnceForTraining()
    {
        foreach (var cell in _mazeGrid)
            cell.ResetCell();

        GenerateMaze(null, _mazeGrid[0, 0]);
        InitializeSpawnPoints();
        // Comment out the next line during RL training if you have many areas:
        // ForceAstarRescan();
    }

    private void ForceAstarRescan()
    {
        // NOTE: AstarPath is a singleton. If you place multiple areas in a single scene,
        // rescanning every episode can be expensive and global. Disable for RL training.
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
            if (nextCell != null) GenerateMaze(currentCell, nextCell);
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
        // IMPORTANT: use LOCAL coordinates so each area is independent
        int x = Mathf.RoundToInt(currentCell.transform.localPosition.x);
        int z = Mathf.RoundToInt(currentCell.transform.localPosition.z);

        if (x + 1 < _mazeWidth && !_mazeGrid[x + 1, z].IsVisited) yield return _mazeGrid[x + 1, z];
        if (x - 1 >= 0 && !_mazeGrid[x - 1, z].IsVisited) yield return _mazeGrid[x - 1, z];
        if (z + 1 < _mazeDepth && !_mazeGrid[x, z + 1].IsVisited) yield return _mazeGrid[x, z + 1];
        if (z - 1 >= 0 && !_mazeGrid[x, z - 1].IsVisited) yield return _mazeGrid[x, z - 1];
    }

    private void ClearWalls(MazeCell previousCell, MazeCell currentCell)
    {
        if (previousCell == null) return;

        Vector3 p = previousCell.transform.localPosition;
        Vector3 c = currentCell.transform.localPosition;

        if (p.x < c.x) { previousCell.ClearRightWall(); currentCell.ClearLeftWall(); return; }
        if (p.x > c.x) { previousCell.ClearLeftWall(); currentCell.ClearRightWall(); return; }
        if (p.z < c.z) { previousCell.ClearFrontWall(); currentCell.ClearBackWall(); return; }
        if (p.z > c.z) { previousCell.ClearBackWall(); currentCell.ClearFrontWall(); return; }
    }
}
