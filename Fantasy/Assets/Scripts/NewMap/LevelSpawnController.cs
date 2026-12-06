using System;
using UnityEngine;
using UnityEngine.Tilemaps;

[Serializable]
public class LevelConfig
{
    [Header("Identification")]
    public string levelName = "Level";

    [Header("Map")]
    public GameObject[] mapPrefabs;
    public bool avoidRepeatingLastMap = true;

    [Header("Prefabs")]
    public GameObject playerPrefab;
    public GameObject centipidePrefab;
    public GameObject getOutPrefab;

    [Header("Tags")]
    public string playerSpawnTag = "PlayerSpawn";
    public string centipideSpawnTag = "CentipideSpawn";
    public string getOutTag = "GetOutPoint";

    [Header("Limits")]
    public bool limitCentipedeToMap = true;
    public float centipedeBoundsPadding = 0f;
    public bool useManualCentipedeBounds = false;
    public Vector2 manualBoundsCenter = Vector2.zero;
    public Vector2 manualBoundsSize = new Vector2(20f, 20f);

    [NonSerialized] public int lastMapIndex = -1;
}

public class LevelSpawnController : MonoBehaviour
{
    [Header("Níveis")]
    [SerializeField] private LevelConfig[] levels;
    [SerializeField] private int startLevelIndex = 0;
    [SerializeField] private bool spawnOnStart = true;

    [Header("Player")]
    [SerializeField] private bool reuseExistingPlayer = true;
    [SerializeField] private string playerTag = "Player";

    public int CurrentLevelIndex { get; private set; } = -1;
    public LevelConfig CurrentLevel =>
        (levels != null && CurrentLevelIndex >= 0 && CurrentLevelIndex < levels.Length)
            ? levels[CurrentLevelIndex]
            : null;
    public int LevelCount => levels != null ? levels.Length : 0;
    public bool HasNextLevel => CurrentLevelIndex + 1 < LevelCount;

    public GameObject CurrentMap { get; private set; }

    public Bounds CurrentMapBounds { get; private set; }
    public bool HasMapBounds { get; private set; }

    public GameObject Player { get; private set; }
    public GameObject Centipide { get; private set; }
    public GameObject GetOut { get; private set; }

    public Transform PlayerSpawn { get; private set; }
    public Transform CentipideSpawn { get; private set; }
    public Transform GetOutPoint { get; private set; }

    public event Action<GameObject> MapReady;
    public event Action<LevelSpawnController> Spawned;

    private void Start()
    {
        if (spawnOnStart)
            LoadLevel(startLevelIndex);
    }

    public void LoadLevel(int index)
    {
        if (levels == null || index < 0 || index >= levels.Length)
        {
            return;
        }

        CurrentLevelIndex = index;
        var level = levels[index];

        ClearLevel();

        CurrentMap = SpawnMap(level);
        if (CurrentMap == null) return;

        HasMapBounds = TryGetMapBounds(CurrentMap, out Bounds mapBounds);
        CurrentMapBounds = mapBounds;

        MapReady?.Invoke(CurrentMap);
        SpawnObjects(level, CurrentMap);
    }

    public void ReloadLevel() => LoadLevel(CurrentLevelIndex);

    public bool NextLevel()
    {
        if (!HasNextLevel) return false;
        LoadLevel(CurrentLevelIndex + 1);
        return true;
    }

    public void ClearLevel()
    {
        DestroyNow(CurrentMap);
        DestroyNow(Centipide);
        DestroyNow(GetOut);

        if (!reuseExistingPlayer) DestroyNow(Player);

        CurrentMap = null;
        Player = null;
        Centipide = null;
        GetOut = null;
        PlayerSpawn = null;
        CentipideSpawn = null;
        GetOutPoint = null;
    }

    private static void DestroyNow(GameObject obj)
    {
        if (obj == null) return;

        obj.SetActive(false);
        Destroy(obj);
    }

    private GameObject SpawnMap(LevelConfig level)
    {
        if (level.mapPrefabs == null || level.mapPrefabs.Length == 0)
        {
            return null;
        }

        int index = PickMapIndex(level);
        var map = Instantiate(level.mapPrefabs[index], Vector3.zero, Quaternion.identity);

        var generator = map.GetComponentInChildren<ColorMapGenerator>(true);
        if (generator != null) generator.Generate();

        return map;
    }

    private int PickMapIndex(LevelConfig level)
    {
        int count = level.mapPrefabs.Length;
        int index = UnityEngine.Random.Range(0, count);

        if (level.avoidRepeatingLastMap && count > 1)
        {
            while (index == level.lastMapIndex)
                index = UnityEngine.Random.Range(0, count);
        }

        level.lastMapIndex = index;
        return index;
    }

    private void SpawnObjects(LevelConfig level, GameObject mapRoot)
    {
        PlayerSpawn = FindPoint(mapRoot, level.playerSpawnTag);
        CentipideSpawn = FindPoint(mapRoot, level.centipideSpawnTag);
        GetOutPoint = FindPoint(mapRoot, level.getOutTag);

        SpawnPlayer(level);
        SpawnCentipide(level);
        SpawnGetOut(level);

        Spawned?.Invoke(this);
    }

    private void SpawnPlayer(LevelConfig level)
    {
        if (PlayerSpawn == null) return;

        if (reuseExistingPlayer)
        {
            var existing = GameObject.FindGameObjectWithTag(playerTag);
            if (existing != null)
            {
                Player = existing;
                MoveTo(existing, PlayerSpawn);
                return;
            }
        }

        if (level.playerPrefab != null)
            Player = Instantiate(level.playerPrefab, PlayerSpawn.position, PlayerSpawn.rotation);
    }

    private void SpawnCentipide(LevelConfig level)
    {
        if (CentipideSpawn == null || level.centipidePrefab == null) return;

        Centipide = Instantiate(level.centipidePrefab, CentipideSpawn.position, CentipideSpawn.rotation);

        ApplyCentipedeBounds(level);
    }

    private void ApplyCentipedeBounds(LevelConfig level)
    {
        var head = Centipide.GetComponentInChildren<HeadStateMovement>(true);
        if (head == null) return;

        if (!level.limitCentipedeToMap)
        {
            head.ClearBounds();
            return;
        }

        Vector2 center;
        Vector2 size;

        if (level.useManualCentipedeBounds)
        {
            center = level.manualBoundsCenter;
            size = level.manualBoundsSize;
        }
        else if (HasMapBounds)
        {
            center = CurrentMapBounds.center;
            size = (Vector2)CurrentMapBounds.size + Vector2.one * (level.centipedeBoundsPadding * 2f);
        }
        else
        {
            head.ClearBounds();
            return;
        }

        size = Vector2.Max(size, Vector2.one * 0.1f);
        head.SetBounds(center, size);
    }

    private static bool TryGetMapBounds(GameObject mapRoot, out Bounds bounds)
    {
        bounds = default;
        bool found = false;

        foreach (var tilemap in mapRoot.GetComponentsInChildren<Tilemap>(false))
            tilemap.CompressBounds();

        foreach (var r in mapRoot.GetComponentsInChildren<Renderer>(false))
        {
            if (!r.enabled) continue;
            if (!(r is SpriteRenderer) && !(r is TilemapRenderer)) continue;

            if (!found)
            {
                bounds = r.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(r.bounds);
            }
        }

        return found;
    }

    private void SpawnGetOut(LevelConfig level)
    {
        if (GetOutPoint == null || level.getOutPrefab == null) return;

        GetOut = Instantiate(level.getOutPrefab, GetOutPoint.position, GetOutPoint.rotation, GetOutPoint);
    }

    private static Transform FindPoint(GameObject mapRoot, string tag)
    {
        if (string.IsNullOrEmpty(tag)) return null;

        foreach (Transform t in mapRoot.GetComponentsInChildren<Transform>(true))
        {
            if (t.CompareTag(tag))
                return t;
        }

        return null;
    }

    private static void MoveTo(GameObject obj, Transform point)
    {
        var rb = obj.GetComponent<Rigidbody2D>();

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.position = point.position;
        }

        obj.transform.SetPositionAndRotation(point.position, point.rotation);
    }
}