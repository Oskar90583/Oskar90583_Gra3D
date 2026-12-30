using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Narzędzie edytora: menu "Gra > Zbuduj scenę miasta".
/// Tworzy scenę Assets/Scenes/Miasto.unity z miastem, graczem, autem, zadaniami i HUD.
/// Potem scenę można normalnie edytować ręcznie.
/// </summary>
public static class CityBuilder
{
    const string ScenePath = "Assets/Scenes/Miasto.unity";
    const string BuildingFolder = "Assets/Models/Budynki"; // każdy model lub prefab stąd trafia do miasta
    const string CarModelPath = "Assets/Models/Samochod/Samochod.fbx";
    const string WheelModelPath = "Assets/Models/Samochod/Kolo.fbx";
    const string CourierModelPath = "Assets/Models/Postac/Postac.fbx";
    const string PropFolder = "Assets/Models/Otoczenie/";
    const string MaterialFolder = "Assets/Materials/Klocki";
    const string FontPath = "Assets/Fonts/PixelifySans-Bold.ttf";
    const string VolumePath = "Assets/Settings/MiastoVolume.asset";
    static readonly string[] Trees = { "Drzewo 1", "Drzewo 2", "Drzewo 3" };
    static readonly string[] RequiredModels =
    {
        CarModelPath, WheelModelPath, CourierModelPath, PropFolder + "Drzewo 1.fbx", PropFolder + "Drzewo 2.fbx",
        PropFolder + "Drzewo 3.fbx", PropFolder + "Krzak.fbx", PropFolder + "Latarnia.fbx",
    };
    static readonly Color SkyColor = new Color(0.62f, 0.86f, 0.96f);
    const float MaxFootprint = 17f; // największy budynek, jaki mieści się na działce
    const int NoCameraBlockLayer = 2; // wbudowana warstwa "Ignore Raycast"

    // Wymiary miasta w metrach: 3 x 3 kwartały, drogi co 52 m.
    static readonly float[] Roads = { -78f, -26f, 26f, 78f };
    static readonly float[] Blocks = { -52f, 0f, 52f };
    const float BlockSize = 40f;
    const float CitySize = 168f;
    const float Border = 97f;
    const float CurbHeight = 0.15f;

    static Material asphalt, grass, lawn, pavement, white, dark, wood, markerA, markerB;
    static Material[] walls;

    // Materiały modeli z Blendera, wyszukiwane po nazwie slotu.
    static readonly Dictionary<string, Material> ModelMaterials = new Dictionary<string, Material>();

    [MenuItem("Gra/Zbuduj scenę miasta")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Miasto", "Najpierw zatrzymaj grę (Play).", "OK");
            return;
        }
        List<GameObject> buildings = LoadBuildings();
        bool missing = buildings.Count == 0;
        foreach (string path in RequiredModels)
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                Debug.LogError("Brak modelu: " + path);
                missing = true;
            }
        if (missing)
        {
            EditorUtility.DisplayDialog("Miasto", "Brakuje modeli w folderze Assets/Models.", "OK");
            return;
        }
        if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Miasto",
                "Scena Miasto.unity już istnieje. Zbudowanie jej od nowa usunie Twoje ręczne zmiany w tej scenie.",
                "Zbuduj od nowa", "Anuluj"))
            return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        CreateMaterials();
        Random.InitState(90583); // stałe ziarno: miasto zawsze wygląda tak samo

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        BuildLighting();
        BuildGround();
        BuildBlocks(buildings);
        BuildBorder();
        PlayerController player = BuildPlayer();
        CarController car = BuildCar();
        BuildGameplay(player, car);

        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        Debug.Log("Miasto gotowe: " + ScenePath + ". Wciśnij Play.");
    }

    // ---------------------------------------------------------------- Świat

    static void BuildLighting()
    {
        var sun = new GameObject("Słońce").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 0.95f;
        sun.color = new Color(1f, 0.96f, 0.88f);
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.85f;
        sun.transform.rotation = Quaternion.Euler(52f, -40f, 0f);

        // Jasne, lekko niebieskie cienie dają pogodny, "telefonowy" wygląd.
        RenderSettings.sun = sun;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.66f, 0.7f, 0.8f);
        RenderSettings.ambientEquatorColor = new Color(0.6f, 0.64f, 0.76f);
        RenderSettings.ambientGroundColor = new Color(0.5f, 0.52f, 0.62f);

        // Mgła w kolorze nieba chowa krawędź świata.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = SkyColor;
        RenderSettings.fogStartDistance = 90f;
        RenderSettings.fogEndDistance = 260f;

        BuildPostProcessing();

        // Kamera jest teraz dalej, więc cienie muszą sięgać dalej niż domyślne 50 m.
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp && urp.shadowDistance < 120f)
        {
            urp.shadowDistance = 120f;
            EditorUtility.SetDirty(urp);
        }
    }

    static void BuildPostProcessing()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);
        if (profile == null)
        {
            EnsureFolder("Assets", "Settings");
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumePath);

            var tonemapping = profile.Add<Tonemapping>();
            tonemapping.mode.Override(TonemappingMode.None);
            var color = profile.Add<ColorAdjustments>();
            color.saturation.Override(12f);
            color.contrast.Override(6f);
            var vignette = profile.Add<Vignette>();
            vignette.intensity.Override(0.15f);
            foreach (VolumeComponent component in profile.components)
                AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(profile);
        }
        var volume = new GameObject("Efekty obrazu").AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = profile;
    }

    static void BuildGround()
    {
        Transform parent = Group("Teren");
        // Trawa ma gruby collider (2 m), żeby nic przez nią nie przeleciało.
        Box("Trawa", parent, new Vector3(0f, -1f, 0f), new Vector3(640f, 2f, 640f), grass, true);
        Box("Asfalt", parent, Vector3.zero, new Vector3(CitySize, 0.04f, CitySize), asphalt, false);

        foreach (float road in Roads)
            for (float t = -81f; t <= 81f; t += 6f)
            {
                if (NearIntersection(t)) continue;
                Box("Linia", parent, new Vector3(road, 0.025f, t), new Vector3(0.35f, 0.02f, 2.6f), white, false);
                Box("Linia", parent, new Vector3(t, 0.025f, road), new Vector3(2.6f, 0.02f, 0.35f), white, false);
            }

        // Przejścia dla pieszych z każdej strony skrzyżowania.
        foreach (float x in Roads)
            foreach (float z in Roads)
                foreach (float side in new[] { -7.6f, 7.6f })
                    for (int i = 0; i < 6; i++)
                    {
                        float across = -4.5f + 1.8f * i;
                        if (Mathf.Abs(z + side) < CitySize / 2f)
                            Box("Pas", parent, new Vector3(x + across, 0.025f, z + side), new Vector3(0.9f, 0.02f, 2f), white, false);
                        if (Mathf.Abs(x + side) < CitySize / 2f)
                            Box("Pas", parent, new Vector3(x + side, 0.025f, z + across), new Vector3(2f, 0.02f, 0.9f), white, false);
                    }
    }

    static bool NearIntersection(float t)
    {
        foreach (float road in Roads)
            if (Mathf.Abs(t - road) < 10f) return true;
        return false;
    }

    static List<GameObject> LoadBuildings()
    {
        var result = new List<GameObject>();
        if (!AssetDatabase.IsValidFolder(BuildingFolder)) return result;
        foreach (string guid in AssetDatabase.FindAssets("t:GameObject", new[] { BuildingFolder }))
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (model != null && !result.Contains(model)) result.Add(model);
        }
        return result;
    }

    static void BuildBlocks(List<GameObject> buildings)
    {
        var queue = new List<GameObject>();
        Transform parent = Group("Miasto");
        foreach (float x in Blocks)
            foreach (float z in Blocks)
            {
                Transform block = Group($"Kwartał {x:0} {z:0}", parent);
                bool park = x == 0f && z == 0f;
                Box("Chodnik", block, new Vector3(x, CurbHeight / 2f, z),
                    new Vector3(BlockSize, CurbHeight, BlockSize), pavement, true);

                if (park) BuildPark(block);
                else
                    foreach (float dx in new[] { -9.5f, 9.5f })
                        foreach (float dz in new[] { -9.5f, 9.5f })
                            BuildBuilding(NextBuilding(queue, buildings), block,
                                new Vector3(x + dx, CurbHeight, z + dz), new Vector2(dx, dz));

                // Latarnie na rogach chodnika, ramieniem nad ulicę.
                foreach (float dx in new[] { -18.8f, 18.8f })
                    foreach (float dz in new[] { -18.8f, 18.8f })
                        Prop("Latarnia", block, new Vector3(x + dx, CurbHeight, z + dz), dx > 0f ? 90f : -90f, 1f, new Vector3(0.4f, 4f, 0.4f));

                BuildGreenery(block, x, z);
            }
    }

    /// <summary>Drzewka i krzaki wzdłuż krawężników.</summary>
    static void BuildGreenery(Transform block, float x, float z)
    {
        foreach (float edge in new[] { -18.7f, 18.7f })
            foreach (float along in new[] { -14f, -7f, 7f, 14f })
                for (int axis = 0; axis < 2; axis++)
                {
                    if (Random.value > 0.65f) continue;
                    Vector3 offset = axis == 0 ? new Vector3(edge, 0f, along) : new Vector3(along, 0f, edge);
                    Vector3 position = new Vector3(x, CurbHeight, z) + offset;
                    if (Random.value < 0.3f) BuildBush(block, position);
                    else BuildTree(block, position, 0.75f);
                }
    }

    /// <summary>Losuje bez powtórzeń: dany budynek wraca dopiero, gdy użyto wszystkich.</summary>
    static GameObject NextBuilding(List<GameObject> queue, List<GameObject> all)
    {
        if (queue.Count == 0) queue.AddRange(all);
        int index = Random.Range(0, queue.Count);
        GameObject picked = queue[index];
        queue.RemoveAt(index);
        return picked;
    }

    static void BuildBuilding(GameObject model, Transform parent, Vector3 lot, Vector2 side)
    {
        var building = (GameObject)PrefabUtility.InstantiatePrefab(model);
        building.transform.SetParent(parent, false);

        // Przód modelu (+Z) obracamy do jednej z dwóch ulic przy tej działce.
        float yaw = Random.value < 0.5f ? (side.x > 0f ? 90f : -90f) : (side.y > 0f ? 0f : 180f);
        building.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * building.transform.rotation;

        // Za duże modele zmniejszamy, żeby nie wystawały na drogę.
        Bounds bounds = GetBounds(building);
        float footprint = Mathf.Max(bounds.size.x, bounds.size.z);
        if (footprint > MaxFootprint)
        {
            building.transform.localScale *= MaxFootprint / footprint;
            bounds = GetBounds(building);
        }

        // Środek na środku działki, spód na chodniku.
        building.transform.position += lot - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

        ApplyModelMaterials(building, walls[Random.Range(0, walls.Length)]);
        if (building.GetComponentInChildren<Collider>() == null)
            foreach (MeshFilter filter in building.GetComponentsInChildren<MeshFilter>())
                filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
        foreach (Transform t in building.GetComponentsInChildren<Transform>()) SetStatic(t.gameObject);
    }

    static Bounds GetBounds(GameObject go)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);
        return bounds;
    }

    /// <summary>
    /// Podmienia materiały z FBX na materiały projektu o tej samej nazwie.
    /// Modele z innych źródeł mają inne nazwy, więc zostają przy swoich.
    /// </summary>
    static void ApplyModelMaterials(GameObject go, Material wall)
    {
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            Material[] slots = r.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) continue;
                if (slots[i].name == "Sciana") slots[i] = wall;
                else if (ModelMaterials.TryGetValue(slots[i].name, out Material own)) slots[i] = own;
            }
            r.sharedMaterials = slots;
        }
    }

    static void BuildPark(Transform parent)
    {
        Box("Trawnik", parent, new Vector3(0f, CurbHeight, 0f), new Vector3(34f, 0.06f, 34f), lawn, false);
        Box("Alejka", parent, new Vector3(0f, CurbHeight + 0.03f, 0f), new Vector3(3f, 0.06f, 34f), pavement, false);
        Box("Alejka", parent, new Vector3(0f, CurbHeight + 0.02f, 0f), new Vector3(34f, 0.06f, 3f), pavement, false);
        for (int i = 0; i < 14; i++)
        {
            float x = Random.Range(3.5f, 15f) * (i % 2 == 0 ? 1f : -1f);
            float z = Random.Range(3.5f, 15f) * (i % 4 < 2 ? 1f : -1f);
            if (i % 3 == 2) BuildBush(parent, new Vector3(x, CurbHeight, z));
            else BuildTree(parent, new Vector3(x, CurbHeight, z), Random.Range(0.9f, 1.2f));
        }
        foreach (float side in new[] { -1f, 1f })
        {
            Box("Ławka", parent, new Vector3(side * 2.4f, CurbHeight + 0.45f, 6f), new Vector3(0.6f, 0.1f, 2f), wood, true);
            Box("Ławka", parent, new Vector3(side * 2.4f, CurbHeight + 0.22f, 6f), new Vector3(0.4f, 0.4f, 1.6f), dark, false);
        }
    }

    static void BuildTree(Transform parent, Vector3 position, float scale) =>
        Prop(Trees[Random.Range(0, Trees.Length)], parent, position, 90f * Random.Range(0, 4), scale, new Vector3(0.6f, 2f, 0.6f));

    static void BuildBush(Transform parent, Vector3 position) =>
        Prop("Krzak", parent, position, 90f * Random.Range(0, 4), 1f, new Vector3(1f, 0.7f, 1f));

    /// <summary>Wstawia model otoczenia z prostym colliderem i na warstwie, której kamera nie omija.</summary>
    static void Prop(string name, Transform parent, Vector3 position, float yaw, float scale, Vector3 colliderSize)
    {
        var holder = new GameObject(name);
        holder.transform.SetParent(parent);
        holder.transform.position = position;
        AddModel(PropFolder + name + ".fbx", "Model", holder.transform);
        AddBoxCollider(holder, Vector3.up * colliderSize.y / 2f, colliderSize);
        holder.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        holder.transform.localScale = Vector3.one * scale;
        SetLayer(holder, NoCameraBlockLayer);
        foreach (Transform t in holder.GetComponentsInChildren<Transform>()) SetStatic(t.gameObject);
    }

    static void BuildBorder()
    {
        Transform parent = Group("Granica mapy");
        foreach (float side in new[] { -1f, 1f })
        {
            Box("Płot", parent, new Vector3(side * Border, 0.6f, 0f), new Vector3(0.4f, 1.2f, Border * 2f), wood, true);
            Box("Płot", parent, new Vector3(0f, 0.6f, side * Border), new Vector3(Border * 2f, 1.2f, 0.4f), wood, true);
            InvisibleWall(parent, new Vector3(side * (Border + 1f), 20f, 0f), new Vector3(2f, 44f, Border * 2f + 4f));
            InvisibleWall(parent, new Vector3(0f, 20f, side * (Border + 1f)), new Vector3(Border * 2f + 4f, 44f, 2f));

            for (float t = -90f; t <= 90f; t += 9f)
            {
                BuildTree(parent, new Vector3(side * Random.Range(88f, 94f), 0f, t), Random.Range(0.9f, 1.5f));
                BuildTree(parent, new Vector3(t, 0f, side * Random.Range(88f, 94f)), Random.Range(0.9f, 1.5f));
            }
        }
    }

    static void InvisibleWall(Transform parent, Vector3 center, Vector3 size)
    {
        var wall = new GameObject("Niewidzialna ściana");
        wall.transform.SetParent(parent);
        wall.transform.position = center;
        wall.AddComponent<BoxCollider>().size = size;
    }

    // ---------------------------------------------------------------- Postać i auto

    static PlayerController BuildPlayer()
    {
        var root = new GameObject("Gracz");
        root.transform.position = new Vector3(33.5f, CurbHeight + 0.05f, -54f);
        root.transform.rotation = Quaternion.Euler(0f, -60f, 0f);

        var controller = root.AddComponent<CharacterController>();
        controller.height = 1.8f;
        controller.radius = 0.35f;
        controller.center = new Vector3(0f, 0.93f, 0f);
        controller.stepOffset = 0.35f;

        // Wygląd postaci to model z Blendera; podskoki dodaje HopAnimator.
        Transform model = Child("Model", root.transform);
        AddModel(CourierModelPath, "Kurier", model);
        Assign(root.AddComponent<HopAnimator>(), "model", model);

        SetLayer(root, NoCameraBlockLayer);
        return root.AddComponent<PlayerController>();
    }

    static CarController BuildCar()
    {
        var root = new GameObject("Samochód");
        root.transform.position = new Vector3(29f, 0.15f, -52f); // prawy pas, przodem na północ

        var body = root.AddComponent<Rigidbody>();
        body.mass = 1200f;
        body.linearDamping = 0.05f;
        body.angularDamping = 0.6f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        AddBoxCollider(root, new Vector3(0f, 0.68f, 0f), new Vector3(1.8f, 0.6f, 4.2f));
        AddBoxCollider(root, new Vector3(0f, 1.23f, -0.25f), new Vector3(1.5f, 0.5f, 2.1f));

        // Karoseria z Blendera; początek modelu leży na ziemi pod środkiem auta.
        AddModel(CarModelPath, "Model", root.transform);

        string[] names = { "Koło PL", "Koło PP", "Koło TL", "Koło TP" };
        var colliders = new WheelCollider[4];
        var visuals = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            var position = new Vector3(i % 2 == 0 ? -0.85f : 0.85f, 0.45f, i < 2 ? 1.3f : -1.3f);
            colliders[i] = AddWheel(Child(names[i] + " (fizyka)", root.transform), position);

            visuals[i] = Child(names[i], root.transform);
            visuals[i].localPosition = position + Vector3.down * 0.1f;
            AddModel(WheelModelPath, "Model koła", visuals[i]);
        }

        SetLayer(root, NoCameraBlockLayer);
        var car = root.AddComponent<CarController>();
        Assign(car, "wheels", colliders);
        Assign(car, "wheelVisuals", visuals);
        return car;
    }

    static void AddModel(string path, string name, Transform parent)
    {
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        model.name = name;
        model.transform.SetParent(parent, false);
        ApplyModelMaterials(model, null);
    }

    static WheelCollider AddWheel(Transform holder, Vector3 position)
    {
        holder.localPosition = position;
        var wheel = holder.gameObject.AddComponent<WheelCollider>();
        wheel.radius = 0.35f;
        wheel.mass = 25f;
        wheel.suspensionDistance = 0.2f;
        wheel.forceAppPointDistance = 0.1f;

        JointSpring spring = wheel.suspensionSpring;
        spring.spring = 35000f;
        spring.damper = 4500f;
        spring.targetPosition = 0.5f;
        wheel.suspensionSpring = spring;

        WheelFrictionCurve forward = wheel.forwardFriction;
        forward.stiffness = 1.6f;
        wheel.forwardFriction = forward;
        WheelFrictionCurve sideways = wheel.sidewaysFriction;
        sideways.stiffness = 1.8f;
        wheel.sidewaysFriction = sideways;
        return wheel;
    }

    // ---------------------------------------------------------------- Logika gry i HUD

    static void BuildGameplay(PlayerController player, CarController car)
    {
        var cameraObject = new GameObject("Kamera TPP") { tag = "MainCamera" };
        var camera = cameraObject.AddComponent<Camera>();
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 400f;
        camera.fieldOfView = 35f; // wąski kąt z daleka: efekt zabawkowej makiety
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = SkyColor;
        UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
        cameraData.renderPostProcessing = true;
        cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        cameraObject.AddComponent<AudioListener>();
        cameraObject.transform.position = new Vector3(38f, 4f, -60f);
        cameraObject.transform.LookAt(car.transform);
        var tpp = cameraObject.AddComponent<ThirdPersonCamera>();
        Assign(player, "cameraTransform", cameraObject.transform);

        HUDController hud = BuildHud(cameraObject.transform);

        var manager = new GameObject("GameManager");
        var game = manager.AddComponent<GameManager>();
        Assign(game, "player", player);
        Assign(game, "car", car);
        Assign(game, "tppCamera", tpp);
        Assign(game, "hud", hud);

        var missions = manager.AddComponent<MissionManager>();
        Assign(missions, "game", game);
        Assign(missions, "hud", hud);
        BuildMissions(missions);
    }

    static void BuildMissions(MissionManager manager)
    {
        // tytuł, opis, punkt A (x, z), punkt B (x, z), limit czasu w sekundach
        var data = new (string title, string text, Vector2 a, Vector2 b, float time)[]
        {
            ("Pierwsza przesyłka", "Zawieź paczkę na drugą stronę parku.", new Vector2(29f, -38f), new Vector2(-52f, 29f), 40f),
            ("Części do warsztatu", "Warsztat czeka na części. Jedź na południowy wschód.", new Vector2(-81f, 0f), new Vector2(52f, -81f), 45f),
            ("Ekspresowa dostawa", "Klient się spieszy, a czasu jest mało.", new Vector2(52f, -23f), new Vector2(-29f, 52f), 28f),
            ("Kurs przez całe miasto", "Przejedź z północnego krańca na południowy.", new Vector2(0f, 81f), new Vector2(0f, -81f), 36f),
        };

        Transform parent = Group("Zadania");
        var serialized = new SerializedObject(manager);
        SerializedProperty list = serialized.FindProperty("missions");
        list.arraySize = data.Length;
        for (int i = 0; i < data.Length; i++)
        {
            SerializedProperty m = list.GetArrayElementAtIndex(i);
            m.FindPropertyRelative("title").stringValue = data[i].title;
            m.FindPropertyRelative("description").stringValue = data[i].text;
            m.FindPropertyRelative("timeLimit").floatValue = data[i].time;
            m.FindPropertyRelative("start").objectReferenceValue = Marker($"{i + 1}A {data[i].title}", parent, data[i].a, markerA);
            m.FindPropertyRelative("destination").objectReferenceValue = Marker($"{i + 1}B {data[i].title}", parent, data[i].b, markerB);
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    static Transform Marker(string name, Transform parent, Vector2 position, Material material)
    {
        Transform marker = Child(name, parent);
        marker.position = new Vector3(position.x, 0f, position.y);
        Part(PrimitiveType.Cylinder, "Strefa", marker, new Vector3(0f, 0.6f, 0f), new Vector3(8f, 0.6f, 8f), material);
        Part(PrimitiveType.Cylinder, "Słup światła", marker, new Vector3(0f, 20f, 0f), new Vector3(1f, 20f, 1f), material);
        foreach (var r in marker.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        return marker;
    }

    static HUDController BuildHud(Transform cameraTransform)
    {
        var canvasObject = new GameObject("HUD");
        var canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        Transform root = canvasObject.transform;

        Vector2 topLeft = new Vector2(0f, 1f), top = new Vector2(0.5f, 1f), bottom = new Vector2(0.5f, 0f);
        Vector2 topRight = Vector2.one, bottomRight = new Vector2(1f, 0f), bottomLeft = Vector2.zero, center = Vector2.one * 0.5f;

        Panel("Tło celu", root, topLeft, new Vector2(30f, -30f), new Vector2(640f, 135f), new Color(0.16f, 0.17f, 0.27f, 0.85f));
        Text title = Label("Tytuł celu", root, topLeft, new Vector2(50f, -40f), new Vector2(600f, 45f), 32, TextAnchor.MiddleLeft);
        title.color = new Color(1f, 0.85f, 0.3f);
        Text objective = Label("Opis celu", root, topLeft, new Vector2(50f, -88f), new Vector2(600f, 64f), 24, TextAnchor.UpperLeft);
        Text timer = Label("Czas", root, top, new Vector2(0f, -30f), new Vector2(400f, 100f), 80, TextAnchor.MiddleCenter);
        Text message = Label("Komunikat", root, center, new Vector2(0f, 180f), new Vector2(1300f, 200f), 60, TextAnchor.MiddleCenter);
        Text prompt = Label("Podpowiedź", root, bottom, new Vector2(0f, 150f), new Vector2(1100f, 60f), 36, TextAnchor.MiddleCenter);
        Text speed = Label("Prędkość", root, bottomRight, new Vector2(-50f, 40f), new Vector2(400f, 80f), 56, TextAnchor.MiddleRight);
        Text distance = Label("Dystans", root, topRight, new Vector2(-30f, -150f), new Vector2(160f, 45f), 32, TextAnchor.MiddleCenter);
        Text keys = Label("Sterowanie", root, bottomLeft, new Vector2(30f, 25f), new Vector2(900f, 70f), 22, TextAnchor.LowerLeft);
        keys.text = "WSAD - ruch   Mysz - kamera   F - wsiądź/wysiądź   E - zadanie\n" +
                    "Spacja - skok/hamulec ręczny   R - postaw auto   Esc - pauza";
        title.text = objective.text = timer.text = message.text = prompt.text = speed.text = distance.text = "";

        var arrow = new GameObject("Strzałka").AddComponent<RawImage>();
        arrow.texture = LoadTexture("strzalka_klocki");
        arrow.raycastTarget = false;
        Place(arrow.rectTransform, root, topRight, new Vector2(-60f, -40f), new Vector2(100f, 100f));
        // Obrót wokół środka, a nie rogu.
        arrow.rectTransform.pivot = Vector2.one * 0.5f;
        arrow.rectTransform.anchoredPosition = new Vector2(-110f, -90f);

        GameObject pause = Panel("Pauza", root, center, Vector2.zero, new Vector2(4000f, 4000f), new Color(0f, 0f, 0f, 0.6f));
        Label("Napis", pause.transform, center, Vector2.zero, new Vector2(1200f, 200f), 64, TextAnchor.MiddleCenter).text =
            "PAUZA\nEsc - wróć do gry";
        pause.SetActive(false);

        var hud = canvasObject.AddComponent<HUDController>();
        Assign(hud, "timerText", timer);
        Assign(hud, "objectiveTitle", title);
        Assign(hud, "objectiveText", objective);
        Assign(hud, "messageText", message);
        Assign(hud, "promptText", prompt);
        Assign(hud, "speedText", speed);
        Assign(hud, "distanceText", distance);
        Assign(hud, "arrow", arrow.rectTransform);
        Assign(hud, "pausePanel", pause);
        Assign(hud, "cameraTransform", cameraTransform);
        return hud;
    }

    static Text Label(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, int fontSize, TextAnchor align)
    {
        var text = new GameObject(name).AddComponent<Text>();
        text.font = AssetDatabase.LoadAssetAtPath<Font>(FontPath)
                    ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.alignment = align;
        text.color = Color.white;
        text.raycastTarget = false;
        text.verticalOverflow = VerticalWrapMode.Overflow; // nie ucinaj wysokich liter
        var outline = text.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.16f, 0.17f, 0.27f);
        outline.effectDistance = Vector2.one * Mathf.Max(2f, fontSize / 16f);
        Place(text.rectTransform, parent, anchor, position, size);
        return text;
    }

    static GameObject Panel(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color color)
    {
        var image = new GameObject(name).AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        Place(image.rectTransform, parent, anchor, position, size);
        return image.gameObject;
    }

    static void Place(RectTransform rect, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }

    // ---------------------------------------------------------------- Materiały i siatki

    static void CreateMaterials()
    {
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "Klocki");
        asphalt = Lit("Asfalt", new Color(0.4f, 0.42f, 0.52f));
        grass = Lit("Trawa", Color.white, "trawa_klocki", 40f);
        lawn = Lit("Trawnik", Color.white, "trawa_klocki", 2f);
        pavement = Lit("Chodnik", Color.white, "chodnik_klocki", 10f);
        white = Lit("Linie", Color.white);
        dark = Lit("Ciemny", new Color(0.2f, 0.21f, 0.28f));
        wood = Lit("Drewno", new Color(0.62f, 0.4f, 0.28f));
        walls = new[]
        {
            Lit("Sciana 1", new Color(1f, 0.82f, 0.45f)),
            Lit("Sciana 2", new Color(1f, 0.62f, 0.52f)),
            Lit("Sciana 3", new Color(0.55f, 0.8f, 0.96f)),
            Lit("Sciana 4", new Color(0.98f, 0.93f, 0.84f)),
            Lit("Sciana 5", new Color(0.66f, 0.88f, 0.62f)),
            Lit("Sciana 6", new Color(0.8f, 0.7f, 0.95f)),
        };

        ModelMaterials.Clear();
        foreach (Material m in new[]
        {
            white, dark, wood,
            Lit("Lakier", new Color(0.96f, 0.27f, 0.24f)),
            Lit("Szyba", new Color(0.2f, 0.27f, 0.4f)),
            Lit("Metal", new Color(0.72f, 0.76f, 0.82f)),
            Lit("Guma", new Color(0.15f, 0.15f, 0.2f)),
            Lit("Swiatlo", new Color(1f, 0.93f, 0.55f)),
            Lit("Swiatlo tylne", new Color(0.75f, 0.1f, 0.15f)),
            Lit("Rama", Color.white),
            Lit("Okno", new Color(0.36f, 0.72f, 0.92f)),
            Lit("Dachowka", new Color(0.93f, 0.4f, 0.3f)),
            Lit("Dach", new Color(0.42f, 0.45f, 0.58f)),
            Lit("Markiza", new Color(0.12f, 0.75f, 0.68f)),
            Lit("Beton", new Color(0.82f, 0.83f, 0.87f)),
            Lit("Cegla", new Color(0.9f, 0.5f, 0.4f)),
            Lit("Liscie", new Color(0.36f, 0.74f, 0.3f)),
            Lit("Liscie jasne", new Color(0.55f, 0.85f, 0.35f)),
            Lit("Skora", new Color(1f, 0.8f, 0.64f)),
            Lit("Czapka", new Color(1f, 0.74f, 0.18f)),
            Lit("Koszula", new Color(0.1f, 0.66f, 0.62f)),
            Lit("Spodnie", new Color(0.25f, 0.28f, 0.5f)),
            Lit("Karton", new Color(0.85f, 0.64f, 0.4f)),
            Lit("Tasma", new Color(0.97f, 0.9f, 0.7f)),
            Lit("Kwiat", new Color(1f, 0.5f, 0.7f)),
        })
            ModelMaterials[m.name] = m;

        markerA = Transparent("Znacznik A", new Color(1f, 0.8f, 0.1f, 0.35f));
        markerB = Transparent("Znacznik B", new Color(0.2f, 1f, 0.35f, 0.35f));
    }

    static Material Lit(string name, Color color, string texture = null, float tiling = 1f)
    {
        Material material = LoadOrCreate(name, "Universal Render Pipeline/Lit", out bool created);
        if (!created) return material; // nie nadpisuj ręcznych zmian
        material.SetColor("_BaseColor", color);
        // Bez połysku i odbić: czyste, płaskie kolory.
        material.SetFloat("_Smoothness", 0f);
        material.SetFloat("_SpecularHighlights", 0f);
        material.SetFloat("_EnvironmentReflections", 0f);
        material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        if (texture != null)
        {
            material.SetTexture("_BaseMap", LoadTexture(texture));
            material.SetTextureScale("_BaseMap", Vector2.one * tiling);
        }
        EditorUtility.SetDirty(material);
        return material;
    }

    static Material Transparent(string name, Color color)
    {
        Material material = LoadOrCreate(name, "Universal Render Pipeline/Unlit", out bool created);
        if (!created) return material;
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(material);
        return material;
    }

    static Material LoadOrCreate(string name, string shader, out bool created)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        created = material == null;
        if (created)
        {
            material = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(material, path);
        }
        return material;
    }

    /// <summary>Wczytuje teksturę i ustawia ostre piksele (bez rozmycia).</summary>
    static Texture2D LoadTexture(string name)
    {
        string path = $"Assets/Textures/{name}.png";
        if (AssetImporter.GetAtPath(path) is TextureImporter importer && importer.filterMode != FilterMode.Point)
        {
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (texture == null) Debug.LogWarning("Brak tekstury " + path);
        return texture;
    }

    // ---------------------------------------------------------------- Funkcje pomocnicze

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }

    static Transform Group(string name, Transform parent = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent);
        return go.transform;
    }

    static Transform Child(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    static void Box(string name, Transform parent, Vector3 center, Vector3 size, Material material, bool solid) =>
        Shape(PrimitiveType.Cube, name, parent, center, size, material, solid);

    /// <summary>Statyczny element świata, pozycja w układzie sceny.</summary>
    static void Shape(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material material, bool solid)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.position = position;
        go.transform.localScale = scale;
        go.transform.SetParent(parent, true);
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        if (!solid) Object.DestroyImmediate(go.GetComponent<Collider>());
        SetStatic(go);
    }

    /// <summary>Element modelu bez collidera, pozycja względem rodzica.</summary>
    static Transform Part(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        return go.transform;
    }

    static void AddBoxCollider(GameObject go, Vector3 center, Vector3 size)
    {
        var box = go.AddComponent<BoxCollider>();
        box.center = center;
        box.size = size;
    }

    static void SetStatic(GameObject go) =>
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);

    static void SetLayer(GameObject go, int layer)
    {
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }

    // Pola [SerializeField] są prywatne, więc ustawiamy je przez SerializedObject.
    static void Assign(Object target, string field, Object value)
    {
        var serialized = new SerializedObject(target);
        serialized.FindProperty(field).objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    static void Assign(Object target, string field, Object[] values)
    {
        var serialized = new SerializedObject(target);
        SerializedProperty list = serialized.FindProperty(field);
        list.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}
