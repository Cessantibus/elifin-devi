using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public sealed partial class Level5Game
{
    private const int MaxHealth = 3;
    private const float HitCooldown = 1.8f;

    private sealed class Enemy
    {
        public NavMeshAgent Agent;
        public Transform Visual;
        public Vector3 Spawn;
        public Quaternion Rotation;
        public bool Patrol;
        public float NextDecision;
        public float PursuitUntil;
    }

    private sealed class HealthPickup
    {
        public GameObject Object;
        public float RespawnAt;
    }

    [SerializeField] private Level5SurvivalSettings survivalSettings;
    private readonly List<Enemy> ghosts = new();
    private readonly List<HealthPickup> healthPickups = new();
    private readonly List<Material> survivalMaterials = new();
    private Texture2D keyIcon;
    private int health;
    private float nextHitTime;

    private void CreateSurvivalObjects(Shader shader)
    {
        keyIcon = CreateKeyIcon();
        var used = new List<Vector3> { playerStart };
        CreateGhost("Normal Hayalet", survivalSettings ? survivalSettings.NormalModel : null,
            survivalSettings ? survivalSettings.NormalKonum : null, Color.white, 2.8f, false, used);
        CreateGhost("Kırmızı Hayalet", survivalSettings ? survivalSettings.KirmiziModel : null,
            survivalSettings ? survivalSettings.KirmiziKonum : null, new Color(1f, 0.18f, 0.17f), 3.7f, false, used);
        CreateGhost("Sarı Hayalet", survivalSettings ? survivalSettings.SariModel : null,
            survivalSettings ? survivalSettings.SariKonum : null, new Color(1f, 0.8f, 0.13f), 3.1f, true, used);

        var green = shader ? new Material(shader) { color = new Color(0.1f, 1f, 0.25f) } : null;
        if (green)
        {
            green.SetColor("_EmissionColor", new Color(0.04f, 0.65f, 0.1f));
            green.EnableKeyword("_EMISSION");
            survivalMaterials.Add(green);
        }

        var points = survivalSettings ? survivalSettings.CanNoktalari : null;
        if (points && points.childCount != 0)
        {
            foreach (Transform marker in points)
                CreateHealthPickup(marker.position, green);
            return;
        }

        var defaults = new List<Vector3>(spawnPoints);
        Shuffle(defaults);
        for (int i = 0; i < Mathf.Min(3, defaults.Count); i++)
            CreateHealthPickup(defaults[i] + Vector3.up * 0.85f, green);
    }

    private void CreateGhost(string name, GameObject chosenModel, Transform marker, Color tint,
        float speed, bool patrol, List<Vector3> used)
    {
        Vector3 spawn;
        if (marker && NavMesh.SamplePosition(marker.position, out var hit, 2.5f, filter))
            spawn = hit.position;
        else
        {
            spawn = playerStart;
            float best = -1f;
            foreach (var point in spawnPoints)
            {
                float distance = float.PositiveInfinity;
                foreach (var occupied in used)
                    distance = Mathf.Min(distance, (point - occupied).sqrMagnitude);
                if (distance > best)
                {
                    spawn = point;
                    best = distance;
                }
            }
        }
        used.Add(spawn);

        var root = new GameObject(name);
        root.transform.SetPositionAndRotation(spawn, marker ? marker.rotation : Quaternion.identity);
        var agent = root.AddComponent<NavMeshAgent>();
        agent.agentTypeID = filter.agentTypeID;
        agent.radius = PlayerRadius;
        agent.height = PlayerHeight;
        agent.speed = speed;
        agent.acceleration = 12f;
        agent.angularSpeed = 540f;
        agent.stoppingDistance = 0.25f;

        Material material = ghostMaterial;
        bool defaultModel = !chosenModel || chosenModel == ghostAsset;
        if (!defaultModel || tint != Color.white)
        {
            if (ghostMaterial)
            {
                material = new Material(ghostMaterial) { color = tint, name = name };
                if (!defaultModel)
                {
                    material.SetTexture("_BaseMap", null);
                    material.SetTexture("_EmissionMap", null);
                    var source = chosenModel.GetComponentInChildren<Renderer>()?.sharedMaterial;
                    if (source)
                    {
                        string property = source.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                        if (source.HasProperty(property))
                            material.SetTexture("_BaseMap", source.GetTexture(property));
                    }
                }
                material.SetColor("_EmissionColor", defaultModel ? tint : tint * 0.1f);
                survivalMaterials.Add(material);
            }
        }

        var visual = new GameObject("Ghost Visual").transform;
        visual.SetParent(root.transform, false);
        FitModel(defaultModel ? ghostAsset : chosenModel, visual, 1.45f, 0.12f, false, material);
        ghosts.Add(new Enemy { Agent = agent, Visual = visual, Spawn = spawn, Rotation = root.transform.rotation, Patrol = patrol });
    }

    private void ResetSurvival()
    {
        health = MaxHealth;
        nextHitTime = Time.time + 1f;
        foreach (var ghost in ghosts)
        {
            ghost.NextDecision = 0f;
            ghost.PursuitUntil = 0f;
            ghost.Visual.localPosition = Vector3.zero;
            if (ghost.Agent.Warp(ghost.Spawn))
            {
                ghost.Agent.transform.rotation = ghost.Rotation;
                ghost.Agent.ResetPath();
                ghost.Agent.isStopped = false;
            }
        }
        foreach (var pickup in healthPickups)
        {
            pickup.RespawnAt = 0f;
            pickup.Object.SetActive(true);
        }
    }

    private void UpdateGhosts()
    {
        var feet = player.transform.position;
        var playerChest = feet + player.center;
        for (int i = 0; i < ghosts.Count; i++)
        {
            var ghost = ghosts[i];
            ghost.Visual.localPosition = Vector3.up * ((1f + Mathf.Sin((Time.time - roundStartTime) * 3f + i)) * 0.18f);
            var chest = ghost.Visual.position + Vector3.up * 0.85f;
            var toPlayer = playerChest - chest;
            if (ghost.Agent.isOnNavMesh && Time.time >= ghost.NextDecision)
            {
                ghost.NextDecision = Time.time + 0.2f;
                bool seesPlayer = ghost.Patrol && toPlayer.sqrMagnitude <= 81f &&
                    Vector3.Dot(ghost.Agent.transform.forward, toPlayer.normalized) >= 0.45f &&
                    CanReachPlayer(chest, playerChest);
                if (seesPlayer)
                    ghost.PursuitUntil = Time.time + 2f;

                if (!ghost.Patrol || Time.time < ghost.PursuitUntil)
                {
                    if (NavMesh.SamplePosition(feet, out var target, 1.8f, filter))
                        ghost.Agent.SetDestination(target.position);
                }
                else if (!ghost.Agent.pathPending && (!ghost.Agent.hasPath || ghost.Agent.remainingDistance <= 0.65f))
                {
                    var path = new NavMeshPath();
                    for (int attempt = 0; attempt < 8; attempt++)
                    {
                        var target = spawnPoints[Random.Range(0, spawnPoints.Count)];
                        if ((target - ghost.Agent.transform.position).sqrMagnitude > 4f &&
                            ghost.Agent.CalculatePath(target, path) && path.status == NavMeshPathStatus.PathComplete)
                        {
                            ghost.Agent.SetPath(path);
                            break;
                        }
                    }
                }
            }

            if (Time.time < nextHitTime || toPlayer.sqrMagnitude > CatchDistance * CatchDistance ||
                !CanReachPlayer(chest, playerChest))
                continue;

            health--;
            nextHitTime = Time.time + HitCooldown;
            if (health == 0)
            {
                StartCoroutine(Restart());
                return;
            }
        }
    }

    private bool CanReachPlayer(Vector3 origin, Vector3 playerChest) =>
        !Physics.Linecast(origin, playerChest, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
        || hit.collider == player;

    private void CreateHealthPickup(Vector3 position, Material green)
    {
        var pickup = new GameObject("Yeşil Can Artısı");
        pickup.transform.position = position;
        AddCrossArm(pickup.transform, new Vector3(0.68f, 0.22f, 0.18f), green);
        AddCrossArm(pickup.transform, new Vector3(0.22f, 0.68f, 0.18f), green);
        var light = pickup.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(0.13f, 1f, 0.27f);
        light.range = 1.6f;
        light.intensity = 1.1f;
        healthPickups.Add(new HealthPickup { Object = pickup });
    }

    private static void AddCrossArm(Transform parent, Vector3 scale, Material material)
    {
        var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
        arm.transform.SetParent(parent, false);
        arm.transform.localScale = scale;
        arm.GetComponent<Collider>().enabled = false;
        if (material)
            arm.GetComponent<Renderer>().sharedMaterial = material;
    }

    private void UpdateHealthPickups()
    {
        var chest = player.transform.position + player.center;
        foreach (var pickup in healthPickups)
        {
            if (!pickup.Object.activeSelf && Time.time >= pickup.RespawnAt)
                pickup.Object.SetActive(true);
            if (!pickup.Object.activeSelf)
                continue;

            pickup.Object.transform.rotation = Quaternion.Euler(0f, Time.time * 55f, 0f);
            if (health >= MaxHealth || (pickup.Object.transform.position - chest).sqrMagnitude > 0.73f * 0.73f ||
                !CanReachPlayer(pickup.Object.transform.position, chest))
                continue;

            health++;
            pickup.Object.SetActive(false);
            pickup.RespawnAt = Time.time + (survivalSettings ? Mathf.Max(0f, survivalSettings.CanYenilenmeSuresi) : 12f);
        }
    }

    private void DrawHealthBar(float width)
    {
        var area = new Rect((width - 186f) / 2f, 72f, 186f, 30f);
        GUI.Box(area, GUIContent.none);
        var previous = GUI.color;
        for (int i = 0; i < MaxHealth; i++)
        {
            GUI.color = i < health ? new Color(0.17f, 0.86f, 0.32f) : new Color(0.26f, 0.3f, 0.28f);
            GUI.DrawTexture(new Rect(area.x + 7f + i * 58f, area.y + 7f, 54f, 16f), Texture2D.whiteTexture);
        }
        GUI.color = previous;
    }

    private static Texture2D CreateKeyIcon()
    {
        const int width = 40;
        const int height = 30;
        var icon = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int radiusSquared = (x - 10) * (x - 10) + (y - 15) * (y - 15);
            bool ring = radiusSquared >= 19 && radiusSquared <= 74;
            bool stem = x >= 17 && x <= 36 && y >= 13 && y <= 17;
            bool teeth = y >= 8 && y <= 13 && (x >= 32 && x <= 36 || x >= 25 && x <= 28);
            if (ring || stem || teeth)
                pixels[y * width + x] = y >= 16 ? new Color32(255, 223, 114, 255) : new Color32(230, 158, 36, 255);
        }
        icon.SetPixels32(pixels);
        icon.Apply(false, true);
        return icon;
    }

    private void DestroySurvivalMaterials()
    {
        foreach (var material in survivalMaterials)
            Destroy(material);
        if (keyIcon)
            Destroy(keyIcon);
    }
}