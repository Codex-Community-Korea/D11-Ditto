using UnityEngine;

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
#endif

public sealed class VfxPreviewGallery : MonoBehaviour
{
#if UNITY_EDITOR
    private static readonly string[] PackFolders = { "Assets/Hovl Studio", "Assets/JMO Assets", "Assets/NamuFX" };
    private static readonly string[] PackLabels = { "All", "Hovl", "Cartoon FX", "NamuFX" };
    private static readonly string[] Slots =
    {
        "Player · Q", "Player · E", "Player · R", "Player · LMB",
        "Barbarian_Large", "Druid", "Engineer", "Knight", "Mage", "Ranger", "Rogue", "Rogue_Hooded"
    };

    [SerializeField] private Material stageMaterial;

    private sealed class Entry
    {
        public string Guid;
        public string Path;
        public string Name;
    }

    private Entry[] catalog;
    private Entry[] results;
    private Entry selected;
    private int pack;
    private string search = "";
    private string[] picks;
    private Vector2 resultsScroll;
    private Vector2 picksScroll;
    private Camera previewCamera;
    private GameObject effect;
    private readonly HashSet<GameObject> stageRoots = new();
    private bool repeat;
    private bool moveEmitter;
    private float repeatAt;
    private float playedAt;
    private float distance = 10f;
    private float angle = 25f;
    private string feedback = "";
    private string PreferenceKey => Application.dataPath + "/VfxPreviewGallery/";

    private void Start()
    {
        catalog = AssetDatabase.FindAssets("t:Prefab", PackFolders)
            .Select(guid => new Entry { Guid = guid, Path = AssetDatabase.GUIDToAssetPath(guid) })
            .Where(entry => !entry.Path.Contains("/Demo scenes/", StringComparison.OrdinalIgnoreCase))
            .Where(ContainsEffect)
            .OrderBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        picks = new string[Slots.Length];
        for (int i = 0; i < picks.Length; i++)
            picks[i] = EditorPrefs.GetString(PreferenceKey + i, "");

        CreateStage();
        Filter();
        if (results.Length > 0)
            Select(results[0]);
    }

    private static bool ContainsEffect(Entry entry)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.Path);
        if (prefab == null)
            return false;

        entry.Name = Path.GetFileNameWithoutExtension(entry.Path);
        return prefab.GetComponentInChildren<ParticleSystem>(true) != null
            || prefab.GetComponentInChildren<TrailRenderer>(true) != null
            || prefab.GetComponentInChildren<LineRenderer>(true) != null
            || prefab.GetComponentsInChildren<Component>(true).Any(component => component != null
                && component.GetType().FullName == "UnityEngine.VFX.VisualEffect");
    }

    private void CreateStage()
    {
        previewCamera = new GameObject("VFX Preview Camera").AddComponent<Camera>();
        previewCamera.transform.SetParent(transform);
        previewCamera.gameObject.tag = "MainCamera";
        previewCamera.clearFlags = CameraClearFlags.SolidColor;
        previewCamera.backgroundColor = new Color(0.055f, 0.07f, 0.095f);
        previewCamera.fieldOfView = 48f;
        previewCamera.gameObject.AddComponent<AudioListener>();

        var light = new GameObject("Stage Light").AddComponent<Light>();
        light.transform.SetParent(transform);
        light.transform.rotation = Quaternion.Euler(47f, -25f, 0f);
        light.type = LightType.Directional;
        light.intensity = 1.2f;

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Preview Floor";
        floor.transform.SetParent(transform);
        floor.transform.position = new Vector3(0f, -0.12f, 4f);
        floor.transform.localScale = new Vector3(30f, 0.24f, 30f);
        if (stageMaterial != null)
            floor.GetComponent<Renderer>().sharedMaterial = stageMaterial;
        var tint = new MaterialPropertyBlock();
        tint.SetColor("_BaseColor", new Color(0.16f, 0.18f, 0.22f));
        floor.GetComponent<Renderer>().SetPropertyBlock(tint);

        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            stageRoots.Add(root);
    }

    private void Update()
    {
        if (previewCamera == null)
            return;

        float left = Mathf.Min(320f, Screen.width * 0.29f);
        float right = Mathf.Min(250f, Screen.width * 0.25f);
        previewCamera.rect = new Rect(left / Screen.width, 0f,
            1f - (left + right) / Screen.width, 1f);
        Vector3 focus = new(0f, 0.75f, 2.4f);
        Quaternion view = Quaternion.Euler(28f, angle, 0f);
        previewCamera.transform.SetPositionAndRotation(focus - view * Vector3.forward * distance, view);

        if (moveEmitter && effect != null)
        {
            float travel = Mathf.Clamp01((Time.unscaledTime - playedAt) / 1.3f);
            float sweep = Mathf.Sin(travel * Mathf.PI);
            effect.transform.position = new Vector3(sweep * 1.5f, 0.12f + sweep * 0.7f, travel * 6f);
        }

        if (repeat && selected != null && Time.unscaledTime >= repeatAt)
            Replay();
    }

    private void Filter()
    {
        results = catalog.Where(entry => (pack == 0 || entry.Path.StartsWith(PackFolders[pack - 1] + "/",
                StringComparison.OrdinalIgnoreCase))
            && entry.Path.IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        resultsScroll = Vector2.zero;
    }

    private void Select(Entry entry)
    {
        selected = entry;
        feedback = "";
        Replay();
    }

    private void Replay()
    {
        if (effect != null)
        {
            effect.SetActive(false);
            Destroy(effect);
        }
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            if (!stageRoots.Contains(root))
            {
                root.SetActive(false);
                Destroy(root);
            }
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(selected.Path);
        if (prefab == null)
            return;

        effect = Instantiate(prefab, new Vector3(0f, 0.12f, 0f), prefab.transform.rotation, transform);
        effect.SetActive(true);
        playedAt = Time.unscaledTime;
        repeatAt = playedAt + 4f;
    }

    private void OnGUI()
    {
        if (catalog == null)
            return;

        float left = Mathf.Min(320f, Screen.width * 0.29f);
        float right = Mathf.Min(250f, Screen.width * 0.25f);
        DrawCatalog(new Rect(0f, 0f, left, Screen.height));
        DrawPicks(new Rect(Screen.width - right, 0f, right, Screen.height));
        DrawPreviewControls(new Rect(left + 8f, 8f, Screen.width - left - right - 16f, 122f));
    }

    private void DrawCatalog(Rect area)
    {
        GUI.Box(area, GUIContent.none);
        GUILayout.BeginArea(new Rect(area.x + 8f, 8f, area.width - 16f, area.height - 16f));
        GUILayout.Label($"Effects  {results.Length} / {catalog.Length}");
        int newPack = GUILayout.Toolbar(pack, PackLabels);
        string newSearch = GUILayout.TextField(search);
        if (newPack != pack || newSearch != search)
        {
            pack = newPack;
            search = newSearch;
            Filter();
        }

        resultsScroll = GUILayout.BeginScrollView(resultsScroll);
        foreach (Entry entry in results)
        {
            Color previous = GUI.backgroundColor;
            if (entry == selected)
                GUI.backgroundColor = new Color(0.4f, 0.75f, 1f);
            bool clicked = GUILayout.Button(new GUIContent(entry.Name, entry.Path));
            GUI.backgroundColor = previous;
            if (clicked)
                Select(entry);
        }
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    private void DrawPreviewControls(Rect area)
    {
        if (selected == null)
            return;

        GUILayout.BeginArea(area, GUI.skin.box);
        GUILayout.Label(new GUIContent(selected.Name, selected.Path));
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Replay"))
            Replay();
        bool newRepeat = GUILayout.Toggle(repeat, "Repeat");
        if (newRepeat && !repeat)
            repeatAt = Time.unscaledTime;
        repeat = newRepeat;
        if (GUILayout.Button("Locate"))
            EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(selected.Path));
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Zoom", GUILayout.Width(42f));
        distance = GUILayout.HorizontalSlider(distance, 3.5f, 22f);
        GUILayout.Label("Angle", GUILayout.Width(42f));
        angle = GUILayout.HorizontalSlider(angle, -180f, 180f);
        GUILayout.EndHorizontal();
        moveEmitter = GUILayout.Toggle(moveEmitter, "Move emitter (trail / projectile)");
        GUILayout.EndArea();
    }

    private void DrawPicks(Rect area)
    {
        GUI.Box(area, GUIContent.none);
        GUILayout.BeginArea(new Rect(area.x + 8f, 8f, area.width - 16f, area.height - 16f));
        GUILayout.Label("Shortlist");
        picksScroll = GUILayout.BeginScrollView(picksScroll);
        for (int i = 0; i < Slots.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(picks[i]);
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(Slots[i]);
            if (string.IsNullOrEmpty(path))
                GUILayout.Label("—");
            else if (GUILayout.Button(Path.GetFileNameWithoutExtension(path)))
            {
                Entry entry = Array.Find(catalog, candidate => candidate.Guid == picks[i]);
                if (entry != null)
                    Select(entry);
            }
            GUILayout.BeginHorizontal();
            if (selected != null && GUILayout.Button("Assign"))
                SetPick(i, selected.Guid);
            if (!string.IsNullOrEmpty(picks[i]) && GUILayout.Button("Clear"))
                SetPick(i, "");
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }
        GUILayout.EndScrollView();
        if (GUILayout.Button("Copy shortlist"))
        {
            EditorGUIUtility.systemCopyBuffer = string.Join(Environment.NewLine, Slots.Select((slot, index) =>
                slot + "\t" + AssetDatabase.GUIDToAssetPath(picks[index])));
            feedback = "Copied";
        }
        GUILayout.Label(feedback);
        GUILayout.EndArea();
    }

    private void SetPick(int index, string guid)
    {
        picks[index] = guid;
        EditorPrefs.SetString(PreferenceKey + index, guid);
    }
#endif
}
