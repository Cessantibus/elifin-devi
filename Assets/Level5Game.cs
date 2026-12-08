using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed partial class Level5Game : MonoBehaviour
{
    [SerializeField] private GameObject mapAsset;
    [SerializeField] private GameObject keyAsset;
    [SerializeField] private GameObject ghostAsset;
    [SerializeField] private Texture2D ghostBaseColor;
    [SerializeField] private Texture2D ghostEmission;
    [SerializeField] private Shader litShader;

    private const int KeyCount = 5;
    private const float PlayerRadius = 0.32f;
    private const float PlayerHeight = 1.75f;
    private const float CatchDistance = 0.85f;

    private sealed class Key
    {
        public GameObject Object;
        public Transform Pivot;
        public Quaternion SpawnRotation;
        public float Phase;
    }

    private readonly List<Key> keys = new();
    private readonly List<Vector3> spawnPoints = new();
    private NavMeshDataInstance navigation;
    private NavMeshQueryFilter filter;
    private CharacterController player;
    private Camera view;
    private Transform avatar;
    private Vector3 playerStart;
    private float yaw = 0f;
    private float pitch = 19f;
    private float fallSpeed;
    private int collected;
    private bool gameOver;
    private bool won;
    private bool ready;
    private string setupError;
    private Material avatarMaterial;
    private Material ghostMaterial;
    private Material goldMaterial;
    [SerializeField] private Level5KeySettings keySettings;
    private int roundKeyCount;
    private float roundStartTime;

    public void SetAssets(GameObject map, GameObject key, GameObject enemy, Texture2D baseColor,
        Texture2D emission, Shader shader, Level5KeySettings settings, Level5SurvivalSettings survival)
    {
        mapAsset = map;
        keyAsset = key;
        ghostAsset = enemy;
        ghostBaseColor = baseColor;
        ghostEmission = emission;
        litShader = shader;
        keySettings = settings;
        survivalSettings = survival;
    }

    private void Start()
    {
        if (!mapAsset || !keyAsset || !ghostAsset)
        {
            setupError = "Harita, anahtar veya hayalet modeli bulunamadı.";
            return;
        }

        var mapMeshes = FindMapMeshes();

        var sources = new List<NavMeshBuildSource>();
        Bounds bounds = default;
        foreach (var mesh in mapMeshes)
        {
            if (!mesh.sharedMesh || !mesh.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled)
                continue;

            if (!mesh.TryGetComponent<MeshCollider>(out var collider))
                collider = mesh.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh.sharedMesh;
            collider.convex = false;
            collider.isTrigger = false;
            collider.enabled = true;

            if (sources.Count == 0)
                bounds = renderer.bounds;
            else
                bounds.Encapsulate(renderer.bounds);

            sources.Add(new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Mesh,
                sourceObject = mesh.sharedMesh,
                transform = mesh.transform.localToWorldMatrix,
                area = 0
            });
        }

        if (sources.Count == 0)
        {
            setupError = "Haritanın çarpışma geometrisi bulunamadı.";
            return;
        }

        Physics.SyncTransforms();
        var settings = NavMesh.GetSettingsByIndex(0);
        settings.agentRadius = PlayerRadius;
        settings.agentHeight = PlayerHeight;
        settings.agentClimb = 0.32f;
        settings.agentSlope = 45f;
        settings.minRegionArea = 2f;
        bounds.Expand(2f);
        var navData = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
        if (navData != null)
            navigation = NavMesh.AddNavMeshData(navData);
        filter = new NavMeshQueryFilter { agentTypeID = settings.agentTypeID, areaMask = NavMesh.AllAreas };
        if (!navigation.valid || !FindSpawnPoints())
        {
            setupError = "Haritada oyuncu, hayalet ve anahtarlar için bağlantılı zemin bulunamadı.";
            return;
        }

        view = Camera.main;
        if (!view)
        {
            view = new GameObject("Third Person Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            view.tag = "MainCamera";
        }

        var playerObject = new GameObject("Player");
        playerObject.transform.position = playerStart;
        player = playerObject.AddComponent<CharacterController>();
        player.height = PlayerHeight;
        player.radius = PlayerRadius;
        player.center = Vector3.up * (PlayerHeight * 0.5f);
        player.stepOffset = 0.32f;
        player.minMoveDistance = 0f;
        avatar = GameObject.CreatePrimitive(PrimitiveType.Capsule).transform;
        avatar.GetComponent<Collider>().enabled = false;
        avatar.SetParent(player.transform, false);
        avatar.localPosition = player.center;
        avatar.localScale = new Vector3(0.54f, 0.86f, 0.54f);
        var shader = litShader ? litShader : Shader.Find("Universal Render Pipeline/Lit");
        if (shader)
        {
            avatarMaterial = new Material(shader) { color = new Color(0.15f, 0.57f, 0.75f) };
            avatar.GetComponent<Renderer>().sharedMaterial = avatarMaterial;

            ghostMaterial = new Material(shader) { name = "Ghost • Base Color and Emission", color = Color.white };
            ghostMaterial.SetTexture("_BaseMap", ghostBaseColor);
            ghostMaterial.SetTexture("_EmissionMap", ghostEmission);
            ghostMaterial.SetColor("_EmissionColor", Color.white);
            ghostMaterial.EnableKeyword("_EMISSION");
            ghostMaterial.SetFloat("_Smoothness", 0.28f);

            var gold = new Color(1f, 0.73f, 0.08f);
            goldMaterial = new Material(shader) { name = "Golden Key • Gold", color = gold };
            goldMaterial.SetFloat("_Metallic", 0.78f);
            goldMaterial.SetFloat("_Smoothness", 0.62f);
            goldMaterial.SetColor("_EmissionColor", gold * 0.17f);
            goldMaterial.EnableKeyword("_EMISSION");
        }

        CreateSurvivalObjects(shader);
        ready = true;
        ResetRound();
        UpdateCamera();
    }

    private MeshFilter[] FindMapMeshes()
    {
        var propMeshes = MeshesOf(keyAsset);
        propMeshes.UnionWith(MeshesOf(ghostAsset));
        if (survivalSettings)
        {
            foreach (var model in survivalSettings.GhostModels())
                if (model)
                    propMeshes.UnionWith(MeshesOf(model));
        }
        var placed = gameObject.scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<MeshFilter>())
            .Where(mesh => mesh.sharedMesh && !propMeshes.Contains(mesh.sharedMesh) &&
                mesh.TryGetComponent<MeshRenderer>(out var renderer) && renderer.enabled)
            .ToArray();

        if (placed.Length > 0)
            return placed;

        return Instantiate(mapAsset).GetComponentsInChildren<MeshFilter>();
    }

    private static HashSet<Mesh> MeshesOf(GameObject asset) =>
        new(asset.GetComponentsInChildren<MeshFilter>(true).Select(mesh => mesh.sharedMesh));
    private bool FindSpawnPoints()
    {
        var mesh = NavMesh.CalculateTriangulation();
        var samples = new List<Vector3>();
        int triangles = mesh.indices.Length / 3;
        if (triangles == 0)
            return false;

        var order = new List<int>(triangles);
        for (int i = 0; i < triangles; i++)
            order.Add(i);
        Shuffle(order);
        foreach (int triangle in order)
        {
            int index = triangle * 3;
            var a = mesh.vertices[mesh.indices[index]];
            var b = mesh.vertices[mesh.indices[index + 1]];
            var c = mesh.vertices[mesh.indices[index + 2]];
            var center = (a + b + c) / 3f;
            var bottom = center + Vector3.up * (PlayerRadius + 0.12f);
            var top = center + Vector3.up * (PlayerHeight - PlayerRadius + 0.08f);
            if (Physics.CheckCapsule(bottom, top, PlayerRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                continue;
            if (samples.Exists(point => (point - center).sqrMagnitude < 2.25f))
                continue;

            samples.Add(center);
            if (samples.Count == 260)
                break;
        }

        var remaining = new List<Vector3>(samples);
        var path = new NavMeshPath();
        while (remaining.Count > spawnPoints.Count)
        {
            var origin = remaining[0];
            remaining.RemoveAt(0);
            var connected = new List<Vector3> { origin };
            for (int i = remaining.Count - 1; i >= 0; i--)
            {
                if (!NavMesh.CalculatePath(origin, remaining[i], filter, path) ||
                    path.status != NavMeshPathStatus.PathComplete)
                    continue;

                connected.Add(remaining[i]);
                remaining.RemoveAt(i);
            }

            if (connected.Count <= spawnPoints.Count)
                continue;
            spawnPoints.Clear();
            spawnPoints.AddRange(connected);
        }

        int minimumPoints = keySettings && keySettings.SpawnPointCount > 0 ? 2 : KeyCount + 2;
        if (spawnPoints.Count < minimumPoints)
            return false;

        Vector3 centerOfPoints = Vector3.zero;
        foreach (var point in spawnPoints)
            centerOfPoints += point;
        centerOfPoints /= spawnPoints.Count;
        playerStart = spawnPoints[0];
        foreach (var point in spawnPoints)
        {
            if ((point - centerOfPoints).sqrMagnitude < (playerStart - centerOfPoints).sqrMagnitude)
                playerStart = point;
        }

        return true;
    }

    private Vector3 GhostStart()
    {
        var farthest = playerStart;
        foreach (var point in spawnPoints)
        {
            if ((point - playerStart).sqrMagnitude > (farthest - playerStart).sqrMagnitude)
                farthest = point;
        }

        return farthest;
    }

    private void ResetRound()
    {
        foreach (var key in keys)
            Destroy(key.Object);
        keys.Clear();

        collected = 0;
        fallSpeed = 0f;
        yaw = 0f;
        pitch = 19f;
        player.enabled = false;
        player.transform.SetPositionAndRotation(playerStart + Vector3.up * 0.08f, Quaternion.identity);
        player.enabled = true;
        ResetSurvival();

        roundStartTime = Time.time;
        if (keySettings && keySettings.SpawnPointCount > 0)
        {
            foreach (Transform marker in keySettings.transform)
                CreateKey(marker.position, marker.rotation);
        }
        else
        {
            var choices = new List<Vector3>(spawnPoints);
            choices.Remove(playerStart);
            choices.Remove(GhostStart());
            Shuffle(choices);
            for (int i = 0; i < KeyCount; i++)
                CreateKey(choices[i] + Vector3.up * 0.95f, Quaternion.identity);
        }

        roundKeyCount = keys.Count;

        gameOver = false;
        won = false;
        LockCursor(true);
    }

    private void CreateKey(Vector3 position, Quaternion spawnRotation)
    {
        var anchor = new GameObject("Golden Key");
        anchor.transform.position = position;
        var pivot = new GameObject("Key Pivot").transform;
        pivot.SetParent(anchor.transform, false);
        FitModel(keyAsset, pivot, 0.55f * 1.5f * 1.5f, 0f, true, goldMaterial);
        var glow = pivot.gameObject.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.73f, 0.22f);
        glow.range = 2.1f;
        glow.intensity = 1.8f;
        keys.Add(new Key
        {
            Object = anchor,
            Pivot = pivot,
            SpawnRotation = spawnRotation,
            Phase = Random.value * 2f * Mathf.PI
        });
    }

    private static void FitModel(GameObject asset, Transform parent, float size, float lift,
        bool centerVertically, Material material)
    {
        var model = Instantiate(asset, parent, false);
        var renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return;

        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
            if (material)
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                    slots[i] = material;
                renderer.sharedMaterials = slots;
            }
        }
        float span = centerVertically ? Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z) : bounds.size.y;
        if (span < 0.001f)
            return;

        model.transform.localScale *= size / span;

        // Align the resized model itself, including any imported FBX root offset.
        bounds = renderers[0].bounds;
        foreach (var renderer in renderers)
            bounds.Encapsulate(renderer.bounds);
        var modelCenter = bounds.center;
        if (!centerVertically)
            modelCenter.y = bounds.min.y;
        model.transform.position += parent.TransformPoint(Vector3.up * lift) - modelCenter;
        foreach (var collider in model.GetComponentsInChildren<Collider>())
            collider.enabled = false;
    }

    private static void Shuffle<T>(List<T> items)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    private void Update()
    {
        if (!ready || gameOver || won)
            return;

        var keyboard = Keyboard.current;
        var mouse = Mouse.current;
        if (keyboard?.escapeKey.wasPressedThisFrame == true)
            LockCursor(false);
        if (mouse?.leftButton.wasPressedThisFrame == true)
            LockCursor(true);

        if (Cursor.lockState == CursorLockMode.Locked && mouse != null)
        {
            var delta = mouse.delta.ReadValue();
            yaw += delta.x * 0.16f;
            pitch = Mathf.Clamp(pitch - delta.y * 0.16f, -10f, 60f);
        }

        Vector2 input = Vector2.zero;
        if (keyboard != null)
        {
            input.x = Axis(keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed,
                keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed);
            input.y = Axis(keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed,
                keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed);
        }

        var move = Quaternion.Euler(0f, yaw, 0f) * new Vector3(input.x, 0f, input.y).normalized;
        if (move.sqrMagnitude > 0f)
            avatar.rotation = Quaternion.LookRotation(move);
        fallSpeed = player.isGrounded && fallSpeed < 0f ? -2f : fallSpeed - 22f * Time.deltaTime;
        player.Move((move * 4.3f + Vector3.up * fallSpeed) * Time.deltaTime);

        if (player.transform.position.y < playerStart.y - 30f)
        {
            StartCoroutine(Restart());
            return;
        }

        UpdateKeys();
        if (collected == roundKeyCount)
        {
            won = true;
            StopChase();
            return;
        }

        UpdateHealthPickups();
        UpdateGhosts();
    }

    private static float Axis(bool positive, bool negative) => (positive ? 1f : 0f) - (negative ? 1f : 0f);

    private void UpdateKeys()
    {
        var center = player.transform.position + player.center;
        var pose = Quaternion.Euler(keySettings ? keySettings.DurusAcisi : Vector3.zero);
        var spinAxis = keySettings ? keySettings.DonusEkseni.normalized : Vector3.up;
        var bobAxis = keySettings ? keySettings.SalinimEkseni.normalized : Vector3.up;
        float speed = keySettings ? keySettings.DonusHizi : 90f;
        float height = keySettings ? keySettings.SalinimMesafesi : 0.24f;
        float period = keySettings ? Mathf.Max(0.05f, keySettings.SalinimSuresi) : 2f;
        float elapsed = Time.time - roundStartTime;
        var spin = spinAxis == Vector3.zero
            ? Quaternion.identity
            : Quaternion.AngleAxis(Mathf.Repeat(elapsed * speed, 360f), spinAxis);
        for (int i = keys.Count - 1; i >= 0; i--)
        {
            var key = keys[i];
            float bob = Mathf.Sin(elapsed * (2f * Mathf.PI / period) + key.Phase) * height;
            key.Pivot.SetPositionAndRotation(key.Object.transform.position + bobAxis * bob,
                spin * key.SpawnRotation * pose);
            var keyPosition = key.Pivot.position;
            var offset = keyPosition - center;
            if (offset.sqrMagnitude > 0.68f * 0.68f ||
                Physics.Linecast(center, keyPosition, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && hit.collider != player)
                continue;

            Destroy(key.Object);
            keys.RemoveAt(i);
            collected++;
        }
    }

    private IEnumerator Restart()
    {
        gameOver = true;
        StopChase();
        yield return new WaitForSecondsRealtime(2.3f);
        ResetRound();
    }

    private void StopChase()
    {
        foreach (var ghost in ghosts)
            if (ghost.Agent.isOnNavMesh)
                ghost.Agent.isStopped = true;
        LockCursor(false);
    }

    private void LateUpdate()
    {
        if (ready)
            UpdateCamera();
    }

    private void UpdateCamera()
    {
        var target = player.transform.position + Vector3.up * 1.48f;
        var rotation = Quaternion.Euler(pitch, yaw, 0f);
        var offset = rotation * new Vector3(0.45f, 0f, -4.1f);
        var direction = offset.normalized;
        float distance = offset.magnitude;
        foreach (var hit in Physics.SphereCastAll(target, 0.19f, direction, distance,
                     Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider != player)
                distance = Mathf.Min(distance, Mathf.Max(0.06f, hit.distance - 0.06f));
        }
        view.transform.SetPositionAndRotation(target + direction * distance, rotation);
        view.nearClipPlane = 0.035f;
        avatar.gameObject.SetActive(distance > 0.75f);
    }

    private void OnGUI()
    {
        if (!ready && string.IsNullOrEmpty(setupError))
            return;

        float scale = Mathf.Min(Screen.width / 900f, Screen.height / 520f);
        var previousMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float width = Screen.width / scale;
        float height = Screen.height / scale;
        var label = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 23,
            fontStyle = FontStyle.Bold,
            normal = { textColor = new Color(1f, 0.84f, 0.43f) }
        };

        if (ready)
        {
            var counter = new Rect((width - 286f) / 2f, 18f, 286f, 45f);
            GUI.Box(counter, GUIContent.none);
            GUI.DrawTexture(new Rect(counter.x + 13f, counter.y + 8f, 36f, 29f), keyIcon);
            GUI.Label(new Rect(counter.x + 42f, counter.y, 232f, counter.height),
                $"Altın anahtar  {collected} / {roundKeyCount}", label);
            DrawHealthBar(width);
        }

        if (won)
        {
            var panel = new Rect((width - 360f) / 2f, (height - 150f) / 2f, 360f, 150f);
            GUI.Box(panel, GUIContent.none);
            GUI.Label(new Rect(panel.x, panel.y + 15f, panel.width, 48f), "YOU WIN", label);
            var button = new Rect(panel.center.x - 82f, panel.y + 80f, 164f, 42f);
            if (GUI.Button(button, "Tekrar Oyna"))
                ResetRound();
        }
        else if (gameOver || !string.IsNullOrEmpty(setupError))
        {
            var panel = new Rect((width - 510f) / 2f, (height - 120f) / 2f, 510f, 120f);
            GUI.Box(panel, GUIContent.none);
            GUI.Label(panel, gameOver ? "GAME OVER\nYeniden başlıyor…" : setupError, label);
        }

        GUI.matrix = previousMatrix;
    }

    private static void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private void OnDestroy()
    {
        if (navigation.valid)
            navigation.Remove();
        if (avatarMaterial)
            Destroy(avatarMaterial);
        if (ghostMaterial)
            Destroy(ghostMaterial);
        if (goldMaterial)
            Destroy(goldMaterial);
        DestroySurvivalMaterials();
        if (ready)
            LockCursor(false);
    }
}

