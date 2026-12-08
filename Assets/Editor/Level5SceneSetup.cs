using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public sealed class Level5SceneSetup : IProcessSceneWithReport
{
    private const string Map = "Assets/level5-zone1-level-design-2002/source/Level5Niv1.obj";
    private const string Key = "Assets/the-golden-key/source/The Key.fbx";
    private const string Ghost = "Assets/3december-fantasy-ghost/source/ghost.fbx";
    private const string GhostTextures = "Assets/3december-fantasy-ghost/textures/";

    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report != null && scene.name == "SampleScene")
            Install(scene);
    }

    static Level5SceneSetup()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
            Install(SceneManager.GetActiveScene());
    }

    [MenuItem("Tools/Level5/Anahtar Ayarları")]
    private static void SelectKeySettings()
    {
        Selection.activeGameObject = GetOrCreateKeySettings().gameObject;
    }

    [MenuItem("Tools/Level5/Anahtar Noktası Ekle")]
    private static void AddKeySpawnPoint()
    {
        var selected = Selection.activeTransform;
        var settings = GetOrCreateKeySettings();
        var sceneView = SceneView.lastActiveSceneView;
        var position = selected && selected != settings.transform
            ? selected.position
            : sceneView ? sceneView.pivot : Vector3.zero;

        var point = new GameObject($"Anahtar Noktası {settings.SpawnPointCount + 1}");
        Undo.RegisterCreatedObjectUndo(point, "Anahtar noktası ekle");
        Undo.SetTransformParent(point.transform, settings.transform, "Anahtar noktası ekle");
        point.transform.SetPositionAndRotation(position, Quaternion.identity);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(settings.gameObject.scene);
        Selection.activeGameObject = point;
    }

    private static Level5KeySettings GetOrCreateKeySettings()
    {
        var scene = SceneManager.GetActiveScene();
        var existing = FindKeySettings(scene);
        if (existing)
            return existing;

        var host = new GameObject("Anahtar Ayarları");
        Undo.RegisterCreatedObjectUndo(host, "Anahtar ayarları oluştur");
        return Undo.AddComponent<Level5KeySettings>(host);
    }

    private static Level5KeySettings FindKeySettings(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
        {
            var settings = root.GetComponentInChildren<Level5KeySettings>();
            if (settings)
                return settings;
        }

        return null;
    }

    [MenuItem("Tools/Level5/Can ve Hayalet Ayarları")]
    private static void SelectSurvivalSettings()
    {
        Selection.activeGameObject = GetOrCreateSurvivalSettings().gameObject;
    }

    [MenuItem("Tools/Level5/Can Noktası Ekle")]
    private static void AddHealthPoint()
    {
        var selected = Selection.activeTransform;
        var settings = GetOrCreateSurvivalSettings();
        if (!settings.CanNoktalari)
        {
            Undo.RecordObject(settings, "Can noktaları grubu oluştur");
            settings.CanNoktalari = CreateMarker("Can Noktaları", settings.transform, settings.transform.position);
        }

        var point = CreateMarker($"Can Noktası {settings.CanNoktalari.childCount + 1}", settings.CanNoktalari,
            MarkerPosition(selected, settings.transform));
        Selection.activeGameObject = point.gameObject;
    }

    [MenuItem("Tools/Level5/Hayalet Konumları Oluştur")]
    private static void CreateGhostPoints()
    {
        var selected = Selection.activeTransform;
        var settings = GetOrCreateSurvivalSettings();
        var position = MarkerPosition(selected, settings.transform);
        Undo.RecordObject(settings, "Hayalet konumları oluştur");
        if (!settings.NormalKonum)
            settings.NormalKonum = CreateMarker("Normal Hayalet Konumu", settings.transform, position);
        if (!settings.KirmiziKonum)
            settings.KirmiziKonum = CreateMarker("Kırmızı Hayalet Konumu", settings.transform, position + Vector3.right * 2f);
        if (!settings.SariKonum)
            settings.SariKonum = CreateMarker("Sarı Hayalet Konumu", settings.transform, position - Vector3.right * 2f);
        Selection.activeGameObject = settings.NormalKonum.gameObject;
    }

    private static Vector3 MarkerPosition(Transform selected, Transform settings)
    {
        if (selected && selected != settings)
            return selected.position;
        var view = SceneView.lastActiveSceneView;
        return view ? view.pivot : Vector3.zero;
    }

    private static Transform CreateMarker(string name, Transform parent, Vector3 position)
    {
        var marker = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(marker, name);
        Undo.SetTransformParent(marker.transform, parent, name);
        marker.transform.position = position;
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(parent.gameObject.scene);
        return marker.transform;
    }

    private static Level5SurvivalSettings GetOrCreateSurvivalSettings()
    {
        var existing = FindSurvivalSettings(SceneManager.GetActiveScene());
        if (existing)
            return existing;
        var host = new GameObject("Can ve Hayalet Ayarları");
        Undo.RegisterCreatedObjectUndo(host, "Can ve hayalet ayarları oluştur");
        return Undo.AddComponent<Level5SurvivalSettings>(host);
    }

    private static Level5SurvivalSettings FindSurvivalSettings(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
        {
            var settings = root.GetComponentInChildren<Level5SurvivalSettings>();
            if (settings)
                return settings;
        }
        return null;
    }

    private static void Install(Scene scene)
    {
        if (!scene.IsValid())
            return;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.GetComponentInChildren<Level5Game>(true))
                return;
        }

        var host = new GameObject("Level5 Game");
        SceneManager.MoveGameObjectToScene(host, scene);
        host.AddComponent<Level5Game>().SetAssets(
            AssetDatabase.LoadAssetAtPath<GameObject>(Map),
            AssetDatabase.LoadAssetAtPath<GameObject>(Key),
            AssetDatabase.LoadAssetAtPath<GameObject>(Ghost),
            AssetDatabase.LoadAssetAtPath<Texture2D>(GhostTextures + "ghost_lambert1_BaseColor.png"),
            AssetDatabase.LoadAssetAtPath<Texture2D>(GhostTextures + "ghost_lambert1_Emissive.png"),
            Shader.Find("Universal Render Pipeline/Lit"),
            FindKeySettings(scene), FindSurvivalSettings(scene));
    }
}

