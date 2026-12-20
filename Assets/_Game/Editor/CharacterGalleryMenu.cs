using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

internal static class CharacterGalleryMenu
{
    private const string AdventurersFolder =
        "Assets/KayKit/Characters/KayKit - Adventurers (for Unity)/Prefabs/Characters";
    private const string AccessoriesFolder =
        "Assets/KayKit/Characters/KayKit - Adventurers (for Unity)/Prefabs/Accessories";
    private const string SkeletonPath = "Assets/SazenGames/Skeleton/Prefabs/Skeleton_110.prefab";
    private const string ScenePath = "Assets/Scenes/CharacterGallery.unity";
    private const int MaxColumns = 5;
    private const float ColumnSpacing = 3.5f;
    private const float RowSpacing = 5f;

    [MenuItem("Tools/Character Gallery/Create Preview Scene")]
    private static void CreateScene()
    {
        GameObject[] prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { AdventurersFolder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Append(SkeletonPath)
            .OrderBy(Path.GetFileNameWithoutExtension, System.StringComparer.OrdinalIgnoreCase)
            .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
            .Where(prefab => prefab != null)
            .ToArray();

        if (prefabs.Length == 0)
        {
            EditorUtility.DisplayDialog("Character Gallery", "No character prefabs were found.", "OK");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        int columns = Mathf.Min(prefabs.Length, MaxColumns);
        int rows = Mathf.CeilToInt((float)prefabs.Length / columns);
        Quaternion viewRotation = Quaternion.Euler(28f, 0f, 0f);
        var gallery = new GameObject("Characters");

        for (int i = 0; i < prefabs.Length; i++)
        {
            int row = i / columns;
            int column = i % columns;
            int itemsInRow = Mathf.Min(columns, prefabs.Length - row * columns);
            Vector3 position = new Vector3(
                (column - (itemsInRow - 1) * 0.5f) * ColumnSpacing,
                0f,
                ((rows - 1) * 0.5f - row) * RowSpacing);

            var model = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[i], gallery.transform);
            PoseAdventurer(model, prefabs[i]);
            model.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0f, 180f, 0f));
            EquipPreviewWeapon(model, prefabs[i].name);

            var label = new GameObject(prefabs[i].name + " Label");
            label.transform.SetParent(gallery.transform, false);
            label.transform.SetPositionAndRotation(position + new Vector3(0f, 0.25f, -1.6f), viewRotation);
            var text = label.AddComponent<TextMesh>();
            text.text = prefabs[i].name;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 64;
            text.characterSize = 0.09f;
            text.color = new Color(0.96f, 0.91f, 0.82f);
        }

        var camera = new GameObject("Gallery Camera").AddComponent<Camera>();
        Vector3 focus = new Vector3(0f, 0.65f, 0f);
        camera.transform.SetPositionAndRotation(focus - viewRotation * Vector3.forward * 24f, viewRotation);
        camera.orthographic = true;
        camera.orthographicSize = Mathf.Max(columns * ColumnSpacing * 0.43f, rows * RowSpacing * 0.36f + 1.25f);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.10f, 0.12f, 0.16f);

        var light = new GameObject("Gallery Light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(45f, -25f, 0f);
        light.color = new Color(1f, 0.9f, 0.78f);
        light.intensity = 1.25f;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.43f, 0.46f, 0.53f);

        string path = AssetDatabase.GenerateUniqueAssetPath(ScenePath);
        if (!EditorSceneManager.SaveScene(scene, path))
            return;

        SceneView sceneView = SceneView.lastActiveSceneView;
        if (sceneView != null)
        {
            sceneView.orthographic = true;
            sceneView.LookAtDirect(focus, viewRotation, camera.orthographicSize);
        }
        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<SceneAsset>(path));
    }

    private static void PoseAdventurer(GameObject model, GameObject prefab)
    {
        if (!AssetDatabase.GetAssetPath(prefab).StartsWith(AdventurersFolder + "/", System.StringComparison.Ordinal))
            return;

        string rig = prefab.name == "Barbarian_Large" ? "Rig_Large" : "Rig_Medium";
        var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(
            $"Assets/KayKit/Characters/Animations/Animations/{rig}/General/Idle_A.anim");
        if (idle == null)
            return;

        Vector3 scale = model.transform.localScale;
        idle.SampleAnimation(model, 0.15f);
        model.transform.localScale = scale;
        foreach (Transform bone in model.GetComponentsInChildren<Transform>(true))
            PrefabUtility.RecordPrefabInstancePropertyModifications(bone);
    }

    private static void EquipPreviewWeapon(GameObject model, string character)
    {
        string weapon = character switch
        {
            "Barbarian" => "sword_2handed",
            "Barbarian_Large" => "axe_2handed_Large",
            "Druid" => "druid_staff",
            "Engineer" => "shotgun",
            "Knight" => "sword_1handed",
            "Mage" => "staff",
            "Ranger" => "bow_withString",
            "Rogue" => "dagger",
            "Rogue_Hooded" => "crossbow_1handed",
            _ => null
        };

        if (weapon == null)
            return;

        Transform[] bones = model.GetComponentsInChildren<Transform>(true);
        AttachAccessory(bones, character == "Ranger" ? "handslot.l" : "handslot.r", weapon);
        if (character == "Knight")
            AttachAccessory(bones, "handslot.l", "shield_square");
    }

    private static void AttachAccessory(Transform[] bones, string slotName, string accessoryName)
    {
        Transform slot = System.Array.Find(bones, bone => bone.name == slotName);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            $"{AccessoriesFolder}/{accessoryName}.prefab");

        if (slot == null || prefab == null)
            return;

        var accessory = (GameObject)PrefabUtility.InstantiatePrefab(prefab, slot);
        accessory.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }
}
