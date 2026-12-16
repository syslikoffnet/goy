using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEngine.UI;

public static class BattlegroundXSceneGenerator
{
    private const string PrefabFolder = "Assets/Prefabs";
    private const string SceneFolder  = "Assets/Scenes";
    private const string MatFolder    = "Assets/Materials";
    private const string AnimFolder   = "Assets/Animations";

    
    [MenuItem("Tools/Battleground X/Generate Full Scene")]
    public static void Generate()
    {
        EnsureFolders();
        // Procedural textures (idempotent, deterministic) — needed before
        // any material is created below.
        BattlegroundX.EditorTools.TextureGenerator.EnsureGenerated();

        
        var playerPrefab     = CreatePlayerPrefab();
        var medkitPrefab     = CreateLootPrefab("Loot_Medkit",     LootType.Medkit,      40, Color.red);
        var rifleAmmoPrefab  = CreateLootPrefab("Loot_RifleAmmo",  LootType.AmmoRifle,   30, new Color(1f, 0.65f, 0f));
        var shotgunAmmoPrefab= CreateLootPrefab("Loot_ShotgunAmmo",LootType.AmmoShotgun, 16, new Color(0.8f, 0.4f, 0f));
        var sniperAmmoPrefab = CreateLootPrefab("Loot_SniperAmmo", LootType.AmmoSniper,   5, new Color(0.3f, 0.3f, 1f));

        
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        
        BuildTerrain();

        
        BuildRoads();
        BuildNamedZones();
        BuildTrees();
        BuildCoverObjects();
        BuildBridges();
        BuildZoneLabels();

        
        var nm = BuildNetworkManager(playerPrefab);
        BuildMatchObjects();
        var spawnParent = BuildSpawnPoints();
        var lootParent  = BuildLootSpawner(medkitPrefab, rifleAmmoPrefab, shotgunAmmoPrefab, sniperAmmoPrefab);

        
        BuildAudioManager();

        
        BuildUI();

        
        BuildVFXManager();

        
        BuildMinimap();

        
        SetupLighting();

        
        var animCtrl = AnimatorControllerGenerator.Generate();

        
        WireAnimatorControllerIntoPrefab(animCtrl);

        
        string scenePath = SceneFolder + "/BattlegroundX_Main.unity";
        EditorSceneManager.SaveScene(scene, scenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorUtility.DisplayDialog("Battleground X — Phase 2",
            "Full scene generated at:\n" + scenePath +
            "\n\nPhase 2 systems wired:\n" +
            "• Animator Controller (Assets/Animations/NetworkPlayer.controller)\n" +
            "• VFX Manager (pooled muzzle flash, hit sparks, blood)\n" +
            "• Minimap (overhead camera + RenderTexture + safe-zone ring)\n" +
            "• Settings Menu (sensitivity, quality, volume)\n" +
            "• Ping Display (RTT via ServerRpc echo)\n" +
            "• Name Tags (world-space TMP billboards)\n\n" +
            "Remaining manual steps:\n" +
            "1. Assign AudioClips to AudioManager in Inspector.\n" +
            "2. Assign animation motions to Animator states.\n" +
            "3. Link Unity Cloud project (Edit → Project Settings → Services).\n" +
            "4. Enable Authentication & Relay in Unity Dashboard.\n" +
            "5. Press Play → Host → share the join code.",
            "Got it!");
    }

    
    
    
    private static void BuildTerrain()
    {
        
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Terrain_Ground";
        ground.transform.localScale = new Vector3(36, 1, 36);  
        ground.transform.position   = Vector3.zero;
        SetTexture(ground, "Grass", new Color(0.85f, 1f, 0.82f), 48f, 48f);
        ground.tag   = "Ground";
        ground.layer = LayerMask.NameToLayer("Ground") >= 0 ? LayerMask.NameToLayer("Ground") : 0;

        
        int[,] hillData = { {-130,0,-130},{130,0,-130},{-130,0,130},{130,0,130},{0,0,-155},{0,0,155} };
        for (int i = 0; i < hillData.GetLength(0); i++)
        {
            var hill = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hill.name = "Hill_" + i;
            hill.transform.position   = new Vector3(hillData[i,0], 2.5f, hillData[i,2]);
            hill.transform.localScale = new Vector3(30, 5, 30);
            SetTexture(hill, "Grass", new Color(0.8f, 0.95f, 0.75f), 8f, 8f);
        }
    }

    
    
    
    private static void BuildRoads()
    {
        var parent = new GameObject("Roads").transform;

        
        CreateRoad(parent, "Road_NS", new Vector3(0, 0.02f, 0),   new Vector3(2, 0.1f, 180));
        CreateRoad(parent, "Road_EW", new Vector3(0, 0.02f, 0),   new Vector3(180, 0.1f, 2));
        
        CreateRoad(parent, "Road_NE", new Vector3(60, 0.02f, 60), new Vector3(1.5f, 0.1f, 80),  45);
        CreateRoad(parent, "Road_NW", new Vector3(-60, 0.02f, 60),new Vector3(1.5f, 0.1f, 80), -45);
        CreateRoad(parent, "Road_SE", new Vector3(60, 0.02f,-60), new Vector3(1.5f, 0.1f, 80),  45);
        CreateRoad(parent, "Road_SW", new Vector3(-60, 0.02f,-60),new Vector3(1.5f, 0.1f, 80), -45);
    }

    private static void CreateRoad(Transform parent, string name, Vector3 pos, Vector3 scale, float yRot = 0)
    {
        var r = GameObject.CreatePrimitive(PrimitiveType.Cube);
        r.name = name;
        r.transform.SetParent(parent);
        r.transform.position   = pos;
        r.transform.localScale = scale;
        r.transform.eulerAngles = new Vector3(0, yRot, 0);
        SetTexture(r, "Asphalt", new Color(0.85f, 0.85f, 0.85f),
            Mathf.Max(1f, scale.x / 2.5f), Mathf.Max(1f, scale.z / 2.5f));
        Object.DestroyImmediate(r.GetComponent<BoxCollider>());
    }

    
    
    
    private static void BuildBuildings()
    {
    }

    private static void BuildNamedZones()
    {
        var parent = new GameObject("NamedZones").transform;
        BuildMilitaryBase(parent, new Vector3(  0, 0,  80));
        BuildSchool      (parent, new Vector3(-80, 0,   0));
        BuildPochinki    (parent, new Vector3( 80, 0,   0));
        BuildHospital    (parent, new Vector3(  0, 0, -80));
        BuildPort        (parent, new Vector3(-80, 0,  80));
        BuildRuins       (parent, new Vector3( 80, 0, -80));
        BuildFarm        (parent, new Vector3(-80, 0, -80));
        BuildShelter     (parent, new Vector3( 80, 0,  80));
    }

    private static void BuildMilitaryBase(Transform parent, Vector3 center)
    {
        var root = new GameObject("Zone_MilitaryBase");
        root.transform.SetParent(parent);
        root.transform.position = center;
        CreateBuilding(root.transform, "Barracks_A",    new Vector3(-15,0, 10), new Vector3(20,6,8));
        CreateBuilding(root.transform, "Barracks_B",    new Vector3( 15,0, 10), new Vector3(20,6,8));
        CreateBuilding(root.transform, "CommandCenter", new Vector3(  0,0,-10), new Vector3(16,10,14));
        CreateBuilding(root.transform, "Armory",        new Vector3(-18,0,-10), new Vector3(8,5,8));
        CreateBuilding(root.transform, "Watchtower_A",  new Vector3(-22,0, 22), new Vector3(4,14,4));
        CreateBuilding(root.transform, "Watchtower_B",  new Vector3( 22,0, 22), new Vector3(4,14,4));
        CreatePerimeter(root.transform, 28f, new Color(0.4f, 0.35f, 0.25f));
        var runway = GameObject.CreatePrimitive(PrimitiveType.Cube);
        runway.name = "Runway";
        runway.transform.SetParent(root.transform);
        runway.transform.localPosition = new Vector3(0, 0.05f, 30);
        runway.transform.localScale    = new Vector3(8, 0.1f, 40);
        SetColor(runway, new Color(0.25f,0.25f,0.25f));
        Object.DestroyImmediate(runway.GetComponent<BoxCollider>());
    }

    private static void BuildSchool(Transform parent, Vector3 center)
    {
        var root = new GameObject("Zone_School");
        root.transform.SetParent(parent);
        root.transform.position = center;
        CreateBuilding(root.transform, "MainBuilding", new Vector3( 0,0, 5), new Vector3(24,10,16));
        CreateBuilding(root.transform, "Gymnasium",    new Vector3( 0,0,-14),new Vector3(18,7,12));
        CreateBuilding(root.transform, "Library",      new Vector3(-16,0,5), new Vector3(8,8,8));
        CreateBuilding(root.transform, "Canteen",      new Vector3( 16,0,5), new Vector3(8,5,8));
        CreateFence(root.transform, 22f, new Color(0.6f,0.6f,0.6f));
    }

    private static void BuildPochinki(Transform parent, Vector3 center)
    {
        var root = new GameObject("Zone_Pochinki");
        root.transform.SetParent(parent);
        root.transform.position = center;
        Vector3[] hpos  = { new(-10,0,10),new(10,0,10),new(-10,0,-10),new(10,0,-10),new(-10,0,0),new(10,0,0),new(0,0,14),new(0,0,-14) };
        Vector3[] hsz   = { new(8,5,8),new(8,6,8),new(7,5,7),new(9,5,8),new(6,5,6),new(7,6,7),new(8,4,8),new(7,5,7) };
        for (int i = 0; i < hpos.Length; i++)
            CreateBuilding(root.transform, "House_" + i, hpos[i], hsz[i]);
        var church = GameObject.CreatePrimitive(PrimitiveType.Cube);
        church.name = "Church";
        church.transform.SetParent(root.transform);
        church.transform.localPosition = Vector3.zero;
        church.transform.localScale    = new Vector3(10,14,10);
        SetColor(church, new Color(0.9f,0.88f,0.82f));
        var steeple = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        steeple.name = "Steeple";
        steeple.transform.SetParent(root.transform);
        steeple.transform.localPosition = new Vector3(0,11,0);
        steeple.transform.localScale    = new Vector3(1.5f,5f,1.5f);
        SetColor(steeple, new Color(0.5f,0.4f,0.3f));
    }

    private static void BuildHospital(Transform parent, Vector3 center)
    {
        var root = new GameObject("Zone_Hospital");
        root.transform.SetParent(parent);
        root.transform.position = center;
        CreateBuilding(root.transform, "MainWing",  new Vector3( 0,0, 0),  new Vector3(20,12,16));
        CreateBuilding(root.transform, "EastWing",  new Vector3(16,0, 0),  new Vector3(10,10,16));
        CreateBuilding(root.transform, "WestWing",  new Vector3(-16,0,0),  new Vector3(10,10,16));
        CreateBuilding(root.transform, "Emergency", new Vector3( 0,0,-14), new Vector3(14,6,8));
        CreateBuilding(root.transform, "Helipad",   new Vector3( 0,0, 16), new Vector3(12,0.5f,12));
        var c1 = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c1.name = "RedCross_H"; c1.transform.SetParent(root.transform);
        c1.transform.localPosition = new Vector3(0,13,0);
        c1.transform.localScale    = new Vector3(6f,1f,1.5f);
        SetColor(c1, Color.red);
        var c2 = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c2.name = "RedCross_V"; c2.transform.SetParent(root.transform);
        c2.transform.localPosition = new Vector3(0,13,0);
        c2.transform.localScale    = new Vector3(1.5f,1f,6f);
        SetColor(c2, Color.red);
    }

    private static void BuildPort(Transform parent, Vector3 center)
    {
        var root = new GameObject("Zone_Port");
        root.transform.SetParent(parent);
        root.transform.position = center;
        CreateBuilding(root.transform, "Warehouse_A", new Vector3(-12,0, 5), new Vector3(18,8,12));
        CreateBuilding(root.transform, "Warehouse_B", new Vector3( 12,0, 5), new Vector3(18,8,12));
        CreateBuilding(root.transform, "Office",      new Vector3(  0,0,-8), new Vector3(10,7,8));
        var colors = new Color[]{ Color.red,Color.blue,new Color(1f,.6f,0f),Color.green,Color.yellow,new Color(.5f,0,.5f) };
        for (int i = 0; i < 6; i++)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = "Container_" + i;
            c.transform.SetParent(root.transform);
            c.transform.localPosition = new Vector3(-14+i*5,1.5f,-16);
            c.transform.localScale    = new Vector3(4,3,8);
            SetColor(c, colors[i]);
        }
        var crane = new GameObject("Crane");
        crane.transform.SetParent(root.transform);
        crane.transform.localPosition = new Vector3(20,0,0);
        var cb = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cb.transform.SetParent(crane.transform);
        cb.transform.localPosition = new Vector3(0,10,0);
        cb.transform.localScale    = new Vector3(1f,10f,1f);
        SetColor(cb, new Color(0.8f,0.7f,0f));
        var ca = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ca.transform.SetParent(crane.transform);
        ca.transform.localPosition = new Vector3(5,20,0);
        ca.transform.localScale    = new Vector3(12,0.5f,0.5f);
        SetColor(ca, new Color(0.8f,0.7f,0f));
    }

    private static void BuildRuins(Transform parent, Vector3 center)
    {
        var root = new GameObject("Zone_Ruins");
        root.transform.SetParent(parent);
        root.transform.position = center;
        var rng = new System.Random(55);
        for (int i = 0; i < 8; i++)
        {
            float x = (float)(rng.NextDouble()*30-15);
            float z = (float)(rng.NextDouble()*30-15);
            float h = 1f + (float)rng.NextDouble()*4f;
            var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
            w.name = "RuinWall_"+i;
            w.transform.SetParent(root.transform);
            w.transform.localPosition = new Vector3(x,h*0.5f,z);
            w.transform.localScale    = new Vector3(6f,h,0.5f);
            w.transform.eulerAngles   = new Vector3(0,(float)(rng.NextDouble()*360),0);
            SetColor(w, new Color(0.5f+(float)rng.NextDouble()*0.2f,0.45f,0.4f));
        }
    }

    private static void BuildFarm(Transform parent, Vector3 center)
    {
        var root = new GameObject("Zone_Farm");
        root.transform.SetParent(parent);
        root.transform.position = center;
        CreateBuilding(root.transform, "Farmhouse", new Vector3(0, 0, 10), new Vector3(14,6,10));
        CreateBuilding(root.transform, "Barn",      new Vector3(0, 0, -8), new Vector3(18,9,12));
        CreateBuilding(root.transform, "Silo_A",    new Vector3(-14,0,0),  new Vector3(4,12,4));
        CreateBuilding(root.transform, "Silo_B",    new Vector3(-18,0,0),  new Vector3(4,10,4));
        for (int row = 0; row < 4; row++)
        for (int col = 0; col < 6; col++)
        {
            var crop = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            crop.name = $"Crop_{row}_{col}";
            crop.transform.SetParent(root.transform);
            crop.transform.localPosition = new Vector3(col*2f-5f,0.5f,row*2f-18f);
            crop.transform.localScale    = new Vector3(0.3f,0.5f,0.3f);
            SetColor(crop, new Color(0.3f,0.7f,0.1f));
        }
    }

    private static void BuildShelter(Transform parent, Vector3 center)
    {
        var root = new GameObject("Zone_Shelter");
        root.transform.SetParent(parent);
        root.transform.position = center;
        CreateBuilding(root.transform, "Bunker",     new Vector3( 0,0, 5), new Vector3(16,4,12));
        CreateBuilding(root.transform, "Hut_A",      new Vector3(-12,0,-5),new Vector3(7,4,7));
        CreateBuilding(root.transform, "Hut_B",      new Vector3( 12,0,-5),new Vector3(7,4,7));
        CreateBuilding(root.transform, "Watchtower", new Vector3( 0,0,-16),new Vector3(4,12,4));
    }

    private static void CreatePerimeter(Transform parent, float halfSize, Color wallColor)
    {
        float s = halfSize;
        CreateWall(parent,"Perim_N",new Vector3(0,1.5f,s),  new Vector3(s*2,3,0.4f));
        CreateWall(parent,"Perim_S",new Vector3(0,1.5f,-s), new Vector3(s*2,3,0.4f));
        CreateWall(parent,"Perim_E",new Vector3(s,1.5f,0),  new Vector3(0.4f,3,s*2));
        CreateWall(parent,"Perim_W",new Vector3(-s,1.5f,0), new Vector3(0.4f,3,s*2));
    }

    private static void CreateFence(Transform parent, float halfSize, Color col)
    {
        float s = halfSize;
        string[] names  = {"Fence_N","Fence_S","Fence_E","Fence_W"};
        Vector3[] pos   = { new(0,.75f,s),new(0,.75f,-s),new(s,.75f,0),new(-s,.75f,0) };
        Vector3[] scales= { new(s*2,1.5f,0.15f),new(s*2,1.5f,0.15f),new(0.15f,1.5f,s*2),new(0.15f,1.5f,s*2) };
        for (int i = 0; i < 4; i++)
        {
            var f = GameObject.CreatePrimitive(PrimitiveType.Cube);
            f.name = names[i]; f.transform.SetParent(parent);
            f.transform.localPosition = pos[i];
            f.transform.localScale    = scales[i];
            SetColor(f, col);
            Object.DestroyImmediate(f.GetComponent<BoxCollider>());
        }
    }

    private static void BuildZoneLabels()
    {
        var parent = new GameObject("ZoneLabels").transform;
        var zones = new (string name, Vector3 pos)[]
        {
            ("MILITARY BASE", new Vector3(  0,8, 80)),
            ("SCHOOL",        new Vector3(-80,8,  0)),
            ("POCHINKI",      new Vector3( 80,8,  0)),
            ("HOSPITAL",      new Vector3(  0,8,-80)),
            ("PORT",          new Vector3(-80,8, 80)),
            ("RUINS",         new Vector3( 80,8,-80)),
            ("FARM",          new Vector3(-80,8,-80)),
            ("SHELTER",       new Vector3( 80,8, 80)),
        };
        foreach (var (name, pos) in zones)
        {
            var go = new GameObject("Label_" + name.Replace(" ","_"));
            go.transform.SetParent(parent);
            go.transform.position     = pos;
            go.transform.eulerAngles  = new Vector3(90,0,0);
            if (go.GetComponent<MeshRenderer>() == null) go.AddComponent<MeshRenderer>();
            if (go.GetComponent<MeshFilter>()   == null) go.AddComponent<MeshFilter>();
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.text         = name;
            tmp.fontSize     = 6f;
            tmp.fontStyle    = FontStyles.Bold;
            tmp.alignment    = TextAlignmentOptions.Center;
            tmp.color        = new Color(1f,0.9f,0.2f);
            tmp.outlineWidth = 0.3f;
            tmp.outlineColor = Color.black;
        }
    }

    private static void CreateBuilding(Transform parent, string name, Vector3 pos, Vector3 size)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent);
        root.transform.position = pos;

        
        float w = size.x, h = size.y, d = size.z, t = 0.4f;
        CreateWall(root.transform, "Wall_N",  new Vector3(0,h/2f, d/2f),  new Vector3(w, h, t));
        CreateWall(root.transform, "Wall_S",  new Vector3(0,h/2f,-d/2f),  new Vector3(w, h, t));
        CreateWall(root.transform, "Wall_E",  new Vector3(w/2f,h/2f,0),   new Vector3(t, h, d));
        CreateWall(root.transform, "Wall_W",  new Vector3(-w/2f,h/2f,0),  new Vector3(t, h, d));
        CreateWall(root.transform, "Roof",    new Vector3(0, h+t/2f, 0),  new Vector3(w+t*2, t, d+t*2));

        root.tag = "Building";
    }

    private static void CreateWall(Transform parent, string name, Vector3 localPos, Vector3 size)
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = name;
        w.transform.SetParent(parent);
        w.transform.localPosition = localPos;
        w.transform.localScale    = size;
        SetTexture(w, "Brick", new Color(0.95f, 0.9f, 0.82f),
            Mathf.Max(1f, size.x / 2f), Mathf.Max(1f, size.y / 2f));
        w.layer = LayerMask.NameToLayer("Building") >= 0 ? LayerMask.NameToLayer("Building") : 0;
    }



    
    
    
    private static void BuildTrees()
    {
        var parent = new GameObject("Vegetation").transform;
        var rng    = new System.Random(42);

        for (int i = 0; i < 120; i++)
        {
            float x = (float)(rng.NextDouble() * 320 - 160);
            float z = (float)(rng.NextDouble() * 320 - 160);

            
            if (Mathf.Abs(x) < 5 || Mathf.Abs(z) < 5) continue;
            
            bool nearBuilding = false;
            foreach (var bz in new[] { new Vector2(60,60), new Vector2(-60,60), new Vector2(60,-60), new Vector2(-60,-60) })
                if (Vector2.Distance(new Vector2(x,z), bz) < 20) { nearBuilding = true; break; }
            if (nearBuilding) continue;

            CreateTree(parent, i, new Vector3(x, 0, z), rng);
        }
    }

    private static void CreateTree(Transform parent, int idx, Vector3 pos, System.Random rng)
    {
        float h    = 4f + (float)rng.NextDouble() * 4f;
        float canR = 1.5f + (float)rng.NextDouble() * 2f;

        var root = new GameObject("Tree_" + idx);
        root.transform.SetParent(parent);
        root.transform.position = pos;

        
        var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        trunk.name = "Trunk";
        trunk.transform.SetParent(root.transform);
        trunk.transform.localPosition = new Vector3(0, h * 0.5f, 0);
        trunk.transform.localScale    = new Vector3(0.3f, h * 0.5f, 0.3f);
        SetTexture(trunk, "Wood", new Color(0.75f, 0.62f, 0.5f), 1f, 2f);

        
        var canopy = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        canopy.name = "Canopy";
        canopy.transform.SetParent(root.transform);
        canopy.transform.localPosition = new Vector3(0, h + canR * 0.5f, 0);
        canopy.transform.localScale    = new Vector3(canR * 2, canR * 1.5f, canR * 2);
        SetTexture(canopy, "Leaf",
            new Color(0.7f + (float)rng.NextDouble() * 0.5f,
                      0.8f + (float)rng.NextDouble() * 0.4f, 0.7f), 2f, 2f);
    }

    
    
    
    private static void BuildCoverObjects()
    {
        var parent = new GameObject("Cover").transform;
        var rng    = new System.Random(99);

        
        for (int i = 0; i < 40; i++)
        {
            float x = (float)(rng.NextDouble() * 280 - 140);
            float z = (float)(rng.NextDouble() * 280 - 140);
            if (Mathf.Abs(x) < 8 && Mathf.Abs(z) < 8) continue;

            var rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rock.name = "Rock_" + i;
            rock.transform.SetParent(parent);
            rock.transform.position   = new Vector3(x, 0.8f, z);
            rock.transform.localScale = new Vector3(
                1f + (float)rng.NextDouble() * 2f,
                0.8f + (float)rng.NextDouble() * 1.5f,
                1f + (float)rng.NextDouble() * 2f);
            rock.transform.eulerAngles = new Vector3(0, (float)(rng.NextDouble() * 360), 0);
            SetTexture(rock, "Stone", new Color(0.9f, 0.9f, 0.9f), 1.5f, 1.5f);
        }

        
        for (int i = 0; i < 20; i++)
        {
            float x = (float)(rng.NextDouble() * 240 - 120);
            float z = (float)(rng.NextDouble() * 240 - 120);
            var sb = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sb.name = "Sandbag_" + i;
            sb.transform.SetParent(parent);
            sb.transform.position   = new Vector3(x, 0.6f, z);
            sb.transform.localScale = new Vector3(3, 1.2f, 0.5f);
            sb.transform.eulerAngles = new Vector3(0, (float)(rng.NextDouble() * 360), 0);
            SetTexture(sb, "Fabric", new Color(0.95f, 0.9f, 0.7f), 3f, 1.2f);
        }

        
        for (int i = 0; i < 30; i++)
        {
            float x = (float)(rng.NextDouble() * 200 - 100);
            float z = (float)(rng.NextDouble() * 200 - 100);
            var barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrel.name = "Barrel_" + i;
            barrel.transform.SetParent(parent);
            barrel.transform.position   = new Vector3(x, 0.6f, z);
            barrel.transform.localScale = new Vector3(0.5f, 0.6f, 0.5f);
            SetTexture(barrel, "Metal", new Color(0.55f, 0.55f, 0.6f), 1f, 1f);
        }
    }

    
    
    
    private static void BuildBridges()
    {
        var parent = new GameObject("Bridges").transform;
        
        // y=2.6 keeps 0.4 m of headroom: a 2 m capsule walks under freely.
        CreateBridge(parent, "Bridge_NS", new Vector3(0, 2.6f, 0), new Vector3(4, 0.4f, 30));
        CreateBridge(parent, "Bridge_EW", new Vector3(0, 2.6f, 0), new Vector3(30, 0.4f, 4));
    }

    private static void CreateBridge(Transform parent, string name, Vector3 pos, Vector3 size)
    {
        var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.name = name;
        b.transform.SetParent(parent);
        b.transform.position   = pos;
        b.transform.localScale = size;
        SetTexture(b, "Wood", new Color(0.9f, 0.85f, 0.78f),
            Mathf.Max(1f, size.x / 2f), Mathf.Max(1f, size.z / 2f));
        
        for (int s = -1; s <= 1; s += 2)
        {
            var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rail.transform.SetParent(b.transform);
            float side = (size.x > size.z) ? (size.z * 0.5f - 0.1f) * s : 0;
            float sideZ= (size.z > size.x) ? (size.x * 0.5f - 0.1f) * s : 0;
            rail.transform.localPosition = new Vector3(side, 0.75f, sideZ);
            rail.transform.localScale    = new Vector3(
                size.x > size.z ? 1f : 0.1f,
                0.3f,
                size.z > size.x ? 1f : 0.1f);
            SetColor(rail, new Color(0.4f, 0.35f, 0.3f));
        }
    }

    
    
    
    private static GameObject BuildNetworkManager(GameObject playerPrefab)
    {
        var nmGo      = new GameObject("NetworkManager");
        var nm        = nmGo.AddComponent<NetworkManager>();
        var transport = nmGo.AddComponent<UnityTransport>();
        nm.NetworkConfig = new NetworkConfig
        {
            NetworkTransport = transport,
            PlayerPrefab     = playerPrefab,
            TickRate         = 30
        };
        return nmGo;
    }

    
    
    
    private static void BuildMatchObjects()
    {
        
        var matchGo = new GameObject("NetworkMatchManager");
        matchGo.AddComponent<NetworkObject>();
        matchGo.AddComponent<NetworkMatchManager>();

        
        var zoneGo = new GameObject("NetworkSafeZone");
        zoneGo.AddComponent<NetworkObject>();
        var zoneVisual = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        zoneVisual.name = "SafeZoneVisual";
        zoneVisual.transform.SetParent(zoneGo.transform);
        zoneVisual.transform.localPosition = new Vector3(0, 0.03f, 0);
        zoneVisual.transform.localScale    = new Vector3(360, 0.02f, 360);
        Object.DestroyImmediate(zoneVisual.GetComponent<Collider>());
        var zoneRend = zoneVisual.GetComponent<Renderer>();
        if (zoneRend != null)
        {
            var mat = new Material(Shader.Find("Standard"));
            mat.color = new Color(0.0f, 0.5f, 1f, 0.25f);
            SetTransparent(mat);
            zoneRend.sharedMaterial = mat;
        }
        var zone = zoneGo.AddComponent<NetworkSafeZone>();
        var zoneSO = new SerializedObject(zone);
        zoneSO.FindProperty("visualRing").objectReferenceValue = zoneVisual.transform;
        zoneSO.ApplyModifiedPropertiesWithoutUndo();

        
        var spawnGo = new GameObject("SpawnManager");
        spawnGo.AddComponent<NetworkObject>();
        spawnGo.AddComponent<SpawnManager>();

        
        var lobbyGo = new GameObject("LobbyManager");
        lobbyGo.AddComponent<NetworkObject>();
        lobbyGo.AddComponent<LobbyManager>();

        
        var audioGo = new GameObject("AudioManager");
        audioGo.AddComponent<AudioManager>();
    }

    
    
    
    private static Transform BuildSpawnPoints()
    {
        var parent = new GameObject("SpawnPoints").transform;

        
        for (int i = 0; i < 10; i++)
        {
            float ang = (i / 10f) * Mathf.PI * 2f;
            float r   = 110f + (i % 3) * 15f;
            var sp = new GameObject("SpawnPoint_" + i);
            sp.transform.SetParent(parent);
            sp.transform.position = new Vector3(Mathf.Sin(ang) * r, 0.5f, Mathf.Cos(ang) * r);
            sp.tag = "SpawnPoint";

            
            var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = "Marker";
            marker.transform.SetParent(sp.transform);
            marker.transform.localPosition = Vector3.zero;
            marker.transform.localScale    = new Vector3(1f, 0.1f, 1f);
            SetColor(marker, new Color(0f, 1f, 0f, 0.5f));
            Object.DestroyImmediate(marker.GetComponent<BoxCollider>());
        }

        
        var sm = Object.FindObjectOfType<SpawnManager>();
        if (sm != null)
        {
            var smSO = new SerializedObject(sm);
            var spArr = smSO.FindProperty("spawnPoints");
            spArr.arraySize = parent.childCount;
            for (int i = 0; i < parent.childCount; i++)
                spArr.GetArrayElementAtIndex(i).objectReferenceValue = parent.GetChild(i);
            smSO.ApplyModifiedPropertiesWithoutUndo();
        }

        return parent;
    }

    
    
    
    private static Transform BuildLootSpawner(
        GameObject medkit, GameObject rifleAmmo, GameObject shotgunAmmo, GameObject sniperAmmo)
    {
        var parent = new GameObject("LootZones").transform;

        
        var rng = new System.Random(7);
        for (int i = 0; i < 30; i++)
        {
            float x = (float)(rng.NextDouble() * 280 - 140);
            float z = (float)(rng.NextDouble() * 280 - 140);

            var lp = new GameObject("LootPoint_" + i);
            lp.transform.SetParent(parent);
            lp.transform.position = new Vector3(x, 0.5f, z);

            
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "LootMarker";
            marker.transform.SetParent(lp.transform);
            marker.transform.localPosition = Vector3.zero;
            marker.transform.localScale    = new Vector3(0.4f, 0.4f, 0.4f);
            SetColor(marker, new Color(1f, 0.85f, 0f));
            Object.DestroyImmediate(marker.GetComponent<SphereCollider>());
        }

        
        var lsGo = new GameObject("LootSpawner");
        lsGo.AddComponent<NetworkObject>();
        var ls = lsGo.AddComponent<LootSpawner>();
        var lsSO = new SerializedObject(ls);
        
        lsSO.FindProperty("medkitPrefab").objectReferenceValue      = medkit?.GetComponent<NetworkLootPickup>();
        lsSO.FindProperty("rifleAmmoPrefab").objectReferenceValue   = rifleAmmo?.GetComponent<NetworkLootPickup>();
        lsSO.FindProperty("shotgunAmmoPrefab").objectReferenceValue = shotgunAmmo?.GetComponent<NetworkLootPickup>();
        lsSO.FindProperty("sniperAmmoPrefab").objectReferenceValue  = sniperAmmo?.GetComponent<NetworkLootPickup>();

        
        var spArr = lsSO.FindProperty("lootSpawnPoints");
        spArr.arraySize = parent.childCount;
        for (int i = 0; i < parent.childCount; i++)
            spArr.GetArrayElementAtIndex(i).objectReferenceValue = parent.GetChild(i);

        lsSO.ApplyModifiedPropertiesWithoutUndo();
        return parent;
    }

    
    
    
    private static void BuildAudioManager()
    {
        
    }

    
    
    
    private static void BuildUI()
    {
        
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        
        var canvasGo = new GameObject("GameCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas   = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode       = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0f;   // width-match: visible canvas is always ±960 wide

        
        var connPanel   = CreatePanel(canvasGo.transform, "ConnectionPanel",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -20), new Vector2(760, 220),
            new Color(0,0,0,0.75f));
        var relayGo     = new GameObject("RelaySessionUI");
        var relay       = relayGo.AddComponent<RelaySessionUI>();

        var joinInput   = CreateInput(connPanel.transform, "JoinCodeInput",   "Enter Relay Join Code", new Vector2(0, -20));
        var codeText    = CreateText(connPanel.transform,  "JoinCodeText",    "JOIN CODE: —",          new Vector2(0, -60), 24);
        var statusText  = CreateText(connPanel.transform,  "StatusText",      "Initializing…",         new Vector2(0, -90), 18);
        var playerList  = CreateText(connPanel.transform,  "PlayerListText",  "",                      new Vector2(0, -130), 16);

        CreateButton(connPanel.transform, "HostButton",  "HOST",     new Vector2(-285, -175), () => relay.HostGame());
        var vsBotsBtn = CreateButton(connPanel.transform, "VsBotsButton", "VS BOTS", new Vector2(-95, -175), () => relay.HostGameWithBots());
        vsBotsBtn.GetComponent<Image>().color = new Color(0.13f, 0.32f, 0.55f);
        CreateButton(connPanel.transform, "JoinButton",  "JOIN",     new Vector2( 95,  -175), () => relay.JoinGame());
        CreateButton(connPanel.transform, "LeaveButton", "LEAVE",    new Vector2( 285, -175), () => relay.LeaveGame());

        var relaySO = new SerializedObject(relay);
        relaySO.FindProperty("joinCodeInput").objectReferenceValue  = joinInput;
        relaySO.FindProperty("joinCodeText").objectReferenceValue   = codeText;
        relaySO.FindProperty("statusText").objectReferenceValue     = statusText;
        relaySO.FindProperty("playerListText").objectReferenceValue = playerList;
        relaySO.ApplyModifiedPropertiesWithoutUndo();

        
        
        // HUD texts are corner-anchored: offsets are safe on every aspect
        // (visible canvas is always ±960 wide; height shrinks to ~±411 on 21:9).
        // HP stack sits bottom-center-left: right of the joystick (x≥310),
        // left of the FIRE button (x≤610) — safe on every aspect ratio.
        var healthText   = CreateText(canvasGo.transform, "HealthText",  "HP: 100", Vector2.zero, 28);
        AnchorTo(healthText.rectTransform, new Vector2(0.5f, 0f), new Vector2(-500, 30));
        healthText.rectTransform.sizeDelta = new Vector2(300, 40);

        var healthSlider = CreateSlider(canvasGo.transform, "HealthSlider", Vector2.zero);
        AnchorTo(healthSlider.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(-500, 65));

        var ammoText      = CreateText(canvasGo.transform, "AmmoText",      "30 / 150",    Vector2.zero, 28);
        AnchorTo(ammoText.rectTransform, new Vector2(1f, 1f), new Vector2(-170, -115));
        ammoText.rectTransform.sizeDelta = new Vector2(300, 40);
        var weaponText    = CreateText(canvasGo.transform, "WeaponNameText","Assault Rifle",Vector2.zero, 20);
        AnchorTo(weaponText.rectTransform, new Vector2(1f, 1f), new Vector2(-170, -150));
        weaponText.rectTransform.sizeDelta = new Vector2(300, 34);
        var reloadingText = CreateText(canvasGo.transform, "ReloadingText", "RELOADING…",  Vector2.zero, 20);
        AnchorTo(reloadingText.rectTransform, new Vector2(1f, 1f), new Vector2(-170, -183));
        reloadingText.rectTransform.sizeDelta = new Vector2(300, 34);

        var playersText = CreateText(canvasGo.transform, "PlayersText",    "⬟ 10",   Vector2.zero, 26);
        AnchorTo(playersText.rectTransform, new Vector2(1f, 1f), new Vector2(-170, -40));
        playersText.rectTransform.sizeDelta = new Vector2(300, 40);
        var timerText   = CreateText(canvasGo.transform, "TimerText",      "15:00",   Vector2.zero, 32);
        AnchorTo(timerText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -40));
        timerText.rectTransform.sizeDelta = new Vector2(300, 44);
        var phaseText   = CreateText(canvasGo.transform, "PhaseText",      "Lobby",   Vector2.zero, 20);
        AnchorTo(phaseText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -80));
        phaseText.rectTransform.sizeDelta = new Vector2(300, 34);

        var zoneText    = CreateText(canvasGo.transform, "ZoneText",       "SAFE",    Vector2.zero, 22);
        AnchorTo(zoneText.rectTransform, new Vector2(1f, 1f), new Vector2(-170, -77));
        zoneText.rectTransform.sizeDelta = new Vector2(300, 36);

        
        var killFeedGo = new GameObject("KillFeedContainer", typeof(RectTransform), typeof(VerticalLayoutGroup));
        killFeedGo.transform.SetParent(canvasGo.transform, false);
        var kfRT = killFeedGo.GetComponent<RectTransform>();
        kfRT.anchorMin        = new Vector2(1,0.5f);
        kfRT.anchorMax        = new Vector2(1,0.5f);
        kfRT.pivot            = new Vector2(1,0.5f);
        kfRT.anchoredPosition = new Vector2(-20, 270);  // above minimap & button cluster
        kfRT.sizeDelta        = new Vector2(400, 200);
        var vlg = killFeedGo.GetComponent<VerticalLayoutGroup>();
        vlg.childAlignment    = TextAnchor.LowerRight;
        vlg.spacing           = 4;

        
        var kfEntry = CreateText(canvasGo.transform, "KillFeedEntry_Prefab", "", Vector2.zero, 18);
        kfEntry.gameObject.SetActive(false);

        
        var matchEndPanel = CreatePanel(canvasGo.transform, "MatchEndPanel",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600, 400),
            new Color(0,0,0,0.9f));
        matchEndPanel.gameObject.SetActive(false);
        var matchResultText = CreateText(matchEndPanel.transform, "MatchResultText", "WINNER!", Vector2.zero, 48);
        var statsText       = CreateText(matchEndPanel.transform, "StatsText", "", new Vector2(0,-80), 22);
        var returnBtn       = CreateButton(matchEndPanel.transform, "ReturnBtn", "Return to Lobby",
            new Vector2(0, -170), null);

        
        var lobbyPanel = CreatePanel(canvasGo.transform, "LobbyStatusPanel",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400, 160),
            new Color(0,0,0,0.6f));
        var readyCountText = CreateText(lobbyPanel.transform, "ReadyCountText", "Ready: 0/0", Vector2.zero, 28);
        var readyBtn       = CreateButton(lobbyPanel.transform, "ReadyButton", "READY", new Vector2(0,-60), null);

        
        var countdownPanel = CreatePanel(canvasGo.transform, "CountdownPanel",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300, 200),
            new Color(0,0,0,0.7f));
        countdownPanel.gameObject.SetActive(false);
        var countdownText = CreateText(countdownPanel.transform, "CountdownText", "5", Vector2.zero, 96);

        
        var hudGo = new GameObject("NetworkHUD");
        var hud   = hudGo.AddComponent<NetworkHUD>();
        var hudSO = new SerializedObject(hud);
        hudSO.FindProperty("healthText").objectReferenceValue        = healthText;
        hudSO.FindProperty("healthSlider").objectReferenceValue      = healthSlider;
        hudSO.FindProperty("ammoText").objectReferenceValue          = ammoText;
        hudSO.FindProperty("weaponNameText").objectReferenceValue    = weaponText;
        hudSO.FindProperty("reloadingText").objectReferenceValue     = reloadingText;
        hudSO.FindProperty("playersText").objectReferenceValue       = playersText;
        hudSO.FindProperty("timerText").objectReferenceValue         = timerText;
        hudSO.FindProperty("phaseText").objectReferenceValue         = phaseText;
        hudSO.FindProperty("zoneText").objectReferenceValue          = zoneText;
        hudSO.FindProperty("killFeedContainer").objectReferenceValue = killFeedGo.transform;
        hudSO.FindProperty("killFeedEntryPrefab").objectReferenceValue = kfEntry;
        hudSO.FindProperty("matchEndPanel").objectReferenceValue     = matchEndPanel.gameObject;
        hudSO.FindProperty("matchResultText").objectReferenceValue   = matchResultText;
        hudSO.FindProperty("statsText").objectReferenceValue         = statsText;
        hudSO.FindProperty("returnToLobbyButton").objectReferenceValue = returnBtn;
        hudSO.FindProperty("lobbyStatusPanel").objectReferenceValue  = lobbyPanel.gameObject;
        hudSO.FindProperty("readyCountText").objectReferenceValue    = readyCountText;
        hudSO.FindProperty("readyButton").objectReferenceValue       = readyBtn;
        // NetworkHUD has no countdown fields — countdown UI is driven by RelaySessionUI
        // (relaySO assignments below), so do not touch hudSO here.
        hudSO.ApplyModifiedPropertiesWithoutUndo();

        
        relaySO.FindProperty("lobbyPanel").objectReferenceValue      = connPanel.gameObject;
        relaySO.FindProperty("countdownPanel").objectReferenceValue  = countdownPanel.gameObject;
        relaySO.FindProperty("countdownText").objectReferenceValue   = countdownText;
        relaySO.ApplyModifiedPropertiesWithoutUndo();

        
        var minimapPanel = CreatePanel(canvasGo.transform, "MinimapPanel",
            new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-85f, 85f), new Vector2(160f, 160f),
            new Color(0f, 0f, 0f, 0.6f));
        var minimapImageGo = new GameObject("MinimapImage",
            typeof(RectTransform), typeof(RawImage));
        minimapImageGo.transform.SetParent(minimapPanel.transform, false);
        var mmRT = minimapImageGo.GetComponent<RectTransform>();
        mmRT.anchorMin = Vector2.zero; mmRT.anchorMax = Vector2.one;
        mmRT.offsetMin = new Vector2(4, 4); mmRT.offsetMax = new Vector2(-4, -4);
        var mmRawImage = minimapImageGo.GetComponent<RawImage>();
        mmRawImage.raycastTarget = false;   // minimap must not eat touch input

        
        hudSO.FindProperty("minimapImage").objectReferenceValue = mmRawImage;

        // Full-screen zone danger overlay (alpha driven by NetworkHUD.RefreshZone)
        var zoneWarnGo = new GameObject("ZoneWarning", typeof(RectTransform), typeof(Image));
        zoneWarnGo.transform.SetParent(canvasGo.transform, false);
        var zwRT = zoneWarnGo.GetComponent<RectTransform>();
        zwRT.anchorMin = Vector2.zero; zwRT.anchorMax = Vector2.one;
        zwRT.offsetMin = Vector2.zero; zwRT.offsetMax = Vector2.zero;
        var zwImg = zoneWarnGo.GetComponent<Image>();
        zwImg.color = Color.clear;
        zwImg.raycastTarget = false;
        hudSO.FindProperty("zoneWarningImage").objectReferenceValue = zwImg;

        hudSO.ApplyModifiedPropertiesWithoutUndo();

        
        var pingText = CreateText(canvasGo.transform, "PingText", "Ping: -- ms",
            Vector2.zero, 18f);
        AnchorTo(pingText.rectTransform, new Vector2(0.5f, 0f), new Vector2(-500f, 95f));
        pingText.rectTransform.sizeDelta = new Vector2(300f, 30f);
        pingText.color = Color.green;

        
        var settingsGo = new GameObject("SettingsMenu");
        var settingsMenu = settingsGo.AddComponent<SettingsMenu>();

        var settingsPanel = CreatePanel(canvasGo.transform, "SettingsPanel",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(560f, 520f),
            new Color(0.05f, 0.05f, 0.05f, 0.95f));
        settingsPanel.gameObject.SetActive(false);

        
        var sensTitleText  = CreateText(settingsPanel.transform, "SensTitle",   "SENSITIVITY",    new Vector2(0, 220), 22);
        var mouseSensLabel = CreateText(settingsPanel.transform, "MouseSensLbl","Mouse Sens: 2.0",new Vector2(-80,180), 18);
        var mouseSensSlider= CreateSlider(settingsPanel.transform, "MouseSensSlider", new Vector2(80, 180));
        var mobSensLabel   = CreateText(settingsPanel.transform, "MobSensLbl",  "Touch Sens: 1.5",new Vector2(-80,140), 18);
        var mobSensSlider  = CreateSlider(settingsPanel.transform, "MobSensSlider", new Vector2(80, 140));

        var graphTitle     = CreateText(settingsPanel.transform, "GraphTitle",  "GRAPHICS",       new Vector2(0, 90),  22);
        
        var qualLabel      = CreateText(settingsPanel.transform, "QualLabel",   "Quality",        new Vector2(-120, 50), 18);

        var audioTitle     = CreateText(settingsPanel.transform, "AudioTitle",  "AUDIO",          new Vector2(0, -10), 22);
        var masterVolLabel = CreateText(settingsPanel.transform, "MasterVolLbl","Master Vol: 1.0",new Vector2(-80,-50), 18);
        var masterVolSlider= CreateSlider(settingsPanel.transform, "MasterVolSlider", new Vector2(80, -50));
        var sfxVolLabel    = CreateText(settingsPanel.transform, "SFXVolLbl",   "SFX Vol: 0.8",  new Vector2(-80,-90), 18);
        var sfxVolSlider   = CreateSlider(settingsPanel.transform, "SFXVolSlider", new Vector2(80, -90));

        var applyBtn  = CreateButton(settingsPanel.transform, "ApplyButton",  "APPLY",  new Vector2(-80, -180), null);
        var closeBtn  = CreateButton(settingsPanel.transform, "CloseButton",  "CLOSE",  new Vector2( 80, -180), null);

        
        var settingsOpenBtn = CreateButton(canvasGo.transform, "SettingsOpenButton", "⚙",
            Vector2.zero, null);
        AnchorTo(settingsOpenBtn.GetComponent<RectTransform>(), new Vector2(1f, 1f),
            new Vector2(-450f, -40f));   // clear of the connection panel and HUD stats

        
        var smSO = new SerializedObject(settingsMenu);
        smSO.FindProperty("settingsPanel").objectReferenceValue      = settingsPanel.gameObject;
        smSO.FindProperty("closeButton").objectReferenceValue        = closeBtn;
        smSO.FindProperty("applyButton").objectReferenceValue        = applyBtn;
        smSO.FindProperty("mouseSensSlider").objectReferenceValue    = mouseSensSlider;
        smSO.FindProperty("mouseSensLabel").objectReferenceValue     = mouseSensLabel;
        smSO.FindProperty("mobileSensSlider").objectReferenceValue   = mobSensSlider;
        smSO.FindProperty("mobileSensLabel").objectReferenceValue    = mobSensLabel;
        smSO.FindProperty("masterVolumeSlider").objectReferenceValue = masterVolSlider;
        smSO.FindProperty("masterVolumeLabel").objectReferenceValue  = masterVolLabel;
        smSO.FindProperty("sfxVolumeSlider").objectReferenceValue    = sfxVolSlider;
        smSO.FindProperty("sfxVolumeLabel").objectReferenceValue     = sfxVolLabel;
        smSO.ApplyModifiedPropertiesWithoutUndo();

        
        settingsOpenBtn.onClick.AddListener(() => settingsMenu.ToggleSettings());

        
        var flashGo = new GameObject("ScreenFlash", typeof(RectTransform), typeof(Image));
        flashGo.transform.SetParent(canvasGo.transform, false);
        var flashRT = flashGo.GetComponent<RectTransform>();
        flashRT.anchorMin = Vector2.zero; flashRT.anchorMax = Vector2.one;
        flashRT.offsetMin = Vector2.zero; flashRT.offsetMax = Vector2.zero;
        var flashImg = flashGo.GetComponent<Image>();
        flashImg.color = new Color(1f, 0f, 0f, 0f);
        flashImg.raycastTarget = false;
        flashGo.SetActive(false);

        
        var vfxGo = Object.FindObjectOfType<VFXManager>()?.gameObject
                    ?? new GameObject("VFXManager");
        var vfx = vfxGo.GetComponent<VFXManager>() ?? vfxGo.AddComponent<VFXManager>();
        var vfxSO = new SerializedObject(vfx);
        vfxSO.FindProperty("screenFlashImage").objectReferenceValue = flashImg;
        vfxSO.ApplyModifiedPropertiesWithoutUndo();

        // ---- Mobile touch controls -------------------------------------
        // Full-screen invisible layer (bottom-most) routes touches:
        // bottom-left zone = floating joystick, everywhere else = look.
        var touchLayerGo = new GameObject("TouchLayer", typeof(RectTransform), typeof(Image));
        touchLayerGo.transform.SetParent(canvasGo.transform, false);
        var tlRT = touchLayerGo.GetComponent<RectTransform>();
        tlRT.anchorMin = Vector2.zero; tlRT.anchorMax = Vector2.one;
        tlRT.offsetMin = Vector2.zero; tlRT.offsetMax = Vector2.zero;
        touchLayerGo.GetComponent<Image>().color = Color.clear;

        var joyBase = new GameObject("JoystickBase", typeof(RectTransform), typeof(Image));
        joyBase.transform.SetParent(touchLayerGo.transform, false);
        var jbRT = joyBase.GetComponent<RectTransform>();
        jbRT.anchorMin = new Vector2(0, 0); jbRT.anchorMax = new Vector2(0, 0);
        jbRT.pivot = new Vector2(0.5f, 0.5f);
        jbRT.anchoredPosition = new Vector2(150, 150);
        jbRT.sizeDelta = new Vector2(240, 240);
        joyBase.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.22f);

        var joyKnob = new GameObject("JoystickKnob", typeof(RectTransform), typeof(Image));
        joyKnob.transform.SetParent(joyBase.transform, false);
        var jkRT = joyKnob.GetComponent<RectTransform>();
        jkRT.anchorMin = new Vector2(0.5f, 0.5f); jkRT.anchorMax = new Vector2(0.5f, 0.5f);
        jkRT.sizeDelta = new Vector2(96, 96);
        joyKnob.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.55f);

        // Touch buttons: all anchored to the bottom-right corner — offsets
        // stay inside the visible area on every aspect (21:9 worst case is
        // ±960 × ±411 canvas units; deepest button reaches y=-400).
        var fireBtn   = CreateButton(canvasGo.transform, "FireButton",   "FIRE",   Vector2.zero, null);
        fireBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(200, 200);
        AnchorTo(fireBtn.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(-150, -300));
        fireBtn.transform.Find("Label").GetComponent<TMP_Text>().fontSize = 32;
        var aimBtn    = CreateButton(canvasGo.transform, "AimButton",    "AIM",    Vector2.zero, null);
        aimBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(130, 130);
        AnchorTo(aimBtn.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(-330, -300));
        aimBtn.transform.Find("Label").GetComponent<TMP_Text>().fontSize = 24;
        var jumpBtn   = CreateButton(canvasGo.transform, "JumpButton",   "JUMP",   Vector2.zero, null);
        jumpBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(150, 150);
        AnchorTo(jumpBtn.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(-340, -140));
        jumpBtn.transform.Find("Label").GetComponent<TMP_Text>().fontSize = 26;
        var reloadBtn = CreateButton(canvasGo.transform, "ReloadButton", "RELOAD", Vector2.zero, null);
        reloadBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(140, 80);
        AnchorTo(reloadBtn.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(-500, -60));
        var crouchBtn = CreateButton(canvasGo.transform, "CrouchButton", "CROUCH", Vector2.zero, null);
        crouchBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(140, 80);
        AnchorTo(crouchBtn.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(-650, -60));
        var swapBtn   = CreateButton(canvasGo.transform, "SwapButton",   "SWAP",   Vector2.zero, null);
        swapBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(140, 80);
        AnchorTo(swapBtn.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(-800, -60));
        var medkitBtn = CreateButton(canvasGo.transform, "MedkitButton", "MED",    Vector2.zero, null);
        medkitBtn.GetComponent<RectTransform>().sizeDelta = new Vector2(140, 90);
        AnchorTo(medkitBtn.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(-800, -175));

        var mim = touchLayerGo.AddComponent<MobileInputManager>();
        var mimSO = new SerializedObject(mim);
        mimSO.FindProperty("joystickBase").objectReferenceValue = jbRT;
        mimSO.FindProperty("joystickKnob").objectReferenceValue = jkRT;
        mimSO.FindProperty("lookPadRect").objectReferenceValue  = tlRT;
        mimSO.FindProperty("fireButton").objectReferenceValue   = fireBtn;
        mimSO.FindProperty("aimButton").objectReferenceValue    = aimBtn;
        mimSO.FindProperty("jumpButton").objectReferenceValue   = jumpBtn;
        mimSO.FindProperty("reloadButton").objectReferenceValue = reloadBtn;
        mimSO.FindProperty("crouchButton").objectReferenceValue = crouchBtn;
        mimSO.FindProperty("medkitButton").objectReferenceValue = medkitBtn;
        mimSO.FindProperty("weaponNextButton").objectReferenceValue = swapBtn;
        mimSO.ApplyModifiedPropertiesWithoutUndo();

        // AIM is hold-to-aim: press = look-down, release = back to hip fire.
        var aimEt = aimBtn.gameObject.AddComponent<EventTrigger>();
        var aimDown = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
        aimDown.callback.AddListener(_ => mim.AimDown());
        aimEt.triggers.Add(aimDown);
        var aimUp = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
        aimUp.callback.AddListener(_ => mim.AimUp());
        aimEt.triggers.Add(aimUp);

        // Crosshair at screen center, under all panels.
        var crossGo = new GameObject("Crosshair", typeof(RectTransform), typeof(TextMeshProUGUI));
        crossGo.transform.SetParent(canvasGo.transform, false);
        var crossRT = crossGo.GetComponent<RectTransform>();
        crossRT.sizeDelta = new Vector2(64, 64);
        var cross = crossGo.GetComponent<TextMeshProUGUI>();
        cross.text = "+";
        cross.fontSize = 30;
        cross.alignment = TextAlignmentOptions.Center;
        cross.color = new Color(1f, 1f, 1f, 0.85f);
        cross.raycastTarget = false;

        // Touch layer sits at the very bottom of the canvas; everything
        // interactive stays above it. Connection panel remains topmost.
        touchLayerGo.transform.SetAsFirstSibling();
        crossGo.transform.SetSiblingIndex(1);
        connPanel.SetAsLastSibling();
    }

    
    
    
    private static void SetupLighting()
    {
        // The default scene camera renders a frozen, uncontrollable view —
        // only the player's own camera (and the spectate camera) may render.
        var mainCam = Camera.main;
        if (mainCam != null) Object.DestroyImmediate(mainCam.gameObject);

        var sun = Object.FindObjectOfType<Light>();
        if (sun != null)
        {
            sun.type      = LightType.Directional;
            sun.intensity = 1.2f;
            sun.color     = new Color(1f, 0.97f, 0.88f);
            sun.shadows   = LightShadows.Soft;
            sun.transform.eulerAngles = new Vector3(55, -30, 0);
        }

        RenderSettings.ambientMode      = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientSkyColor  = new Color(0.5f, 0.6f, 0.7f);
        RenderSettings.fog              = true;
        RenderSettings.fogColor         = new Color(0.7f, 0.75f, 0.8f);
        RenderSettings.fogMode          = FogMode.Linear;
        RenderSettings.fogStartDistance = 100f;
        RenderSettings.fogEndDistance   = 400f;
    }

    
    
    
    private static GameObject CreatePlayerPrefab()
    {
        // Import the glTF character/weapon (glTFast package) before loading.
        if (System.IO.File.Exists("Assets/Models/Soldier.glb"))
            AssetDatabase.ImportAsset("Assets/Models/Soldier.glb", ImportAssetOptions.ForceUpdate);
        if (System.IO.File.Exists("Assets/Models/M4A1.glb"))
            AssetDatabase.ImportAsset("Assets/Models/M4A1.glb", ImportAssetOptions.ForceUpdate);
        AssetDatabase.Refresh();

        GameObject go;
        var soldierPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Soldier.glb");
        if (soldierPrefab != null)
        {
            // ── Real rigged Mixamo soldier (Idle/Walk/Run clips included) ──
            go = new GameObject("NetworkPlayer");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(soldierPrefab);
            model.name = "SoldierModel";
            model.transform.SetParent(go.transform, false);

            // The root Animator (wired later) drives the bones through clip
            // paths remapped below — the importer's own Animator must go.
            var importerAnim = model.GetComponent<Animator>();
            if (importerAnim != null) Object.DestroyImmediate(importerAnim);

            NormalizeModelHeight(model, 1.85f);
            SaveRemappedClips(soldierPrefab, "SoldierModel");
            AttachWeapon(model);
        }
        else
        {
            // ── Fallback: primitive soldier (glTFast missing / glb absent) ──
            go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "NetworkPlayer";
            SetTexture(go, "Fabric", new Color(0.3f, 0.55f, 0.9f), 2f, 2f);

            var skinMat   = BuildMaterial("", new Color(0.95f, 0.76f, 0.62f));
            var vestMat   = BuildMaterial("Fabric", new Color(0.15f, 0.16f, 0.19f), 1f, 1f);
            var helmetMat = BuildMaterial("Metal", new Color(0.24f, 0.28f, 0.22f), 1f, 1f);
            var gunMat    = BuildMaterial("Metal", new Color(0.15f, 0.15f, 0.17f), 1f, 1f);
            var bootMat   = BuildMaterial("Fabric", new Color(0.12f, 0.11f, 0.10f), 1f, 1f);
            var bodyMat   = BuildMaterial("Fabric", new Color(0.30f, 0.55f, 0.90f), 2f, 2f);

            AddPart(go.transform, PrimitiveType.Sphere, "Head",
                new Vector3(0, 2.10f, 0), Vector3.one * 0.46f, Vector3.zero, skinMat);
            AddPart(go.transform, PrimitiveType.Sphere, "Helmet",
                new Vector3(0, 2.20f, 0), new Vector3(0.58f, 0.44f, 0.58f), Vector3.zero, helmetMat);
            AddPart(go.transform, PrimitiveType.Cube, "Vest",
                new Vector3(0, 1.28f, 0), new Vector3(0.78f, 0.72f, 0.55f), Vector3.zero, vestMat);
            AddPart(go.transform, PrimitiveType.Cube, "Arm_L",
                new Vector3(-0.48f, 1.40f, 0.04f), new Vector3(0.17f, 0.56f, 0.17f), Vector3.zero, bodyMat);
            AddPart(go.transform, PrimitiveType.Cube, "Arm_R",
                new Vector3(0.48f, 1.40f, 0.04f), new Vector3(0.17f, 0.56f, 0.17f), Vector3.zero, bodyMat);
            AddPart(go.transform, PrimitiveType.Cube, "Boot_L",
                new Vector3(-0.17f, 0.09f, 0.06f), new Vector3(0.21f, 0.18f, 0.32f), Vector3.zero, bootMat);
            AddPart(go.transform, PrimitiveType.Cube, "Boot_R",
                new Vector3(0.17f, 0.09f, 0.06f), new Vector3(0.21f, 0.18f, 0.32f), Vector3.zero, bootMat);
            AddPart(go.transform, PrimitiveType.Cube, "Gun_Body",
                new Vector3(0.30f, 1.24f, 0.34f), new Vector3(0.08f, 0.16f, 0.90f),
                new Vector3(0f, -18f, 0f), gunMat);
            AddPart(go.transform, PrimitiveType.Cylinder, "Gun_Barrel",
                new Vector3(0.42f, 1.28f, 0.86f), new Vector3(0.05f, 0.22f, 0.05f),
                new Vector3(90f, -18f, 0f), gunMat);
            AddPart(go.transform, PrimitiveType.Cube, "Gun_Mag",
                new Vector3(0.27f, 1.08f, 0.28f), new Vector3(0.07f, 0.24f, 0.13f),
                new Vector3(0f, -18f, 0f), gunMat);
        }

        var capsuleCol = go.GetComponent<CapsuleCollider>();
        if (capsuleCol != null) Object.DestroyImmediate(capsuleCol);
        var cc = go.AddComponent<CharacterController>();
        cc.height = 2f;
        cc.radius = 0.4f;
        cc.center = new Vector3(0, 1f, 0);

        go.layer = LayerMask.NameToLayer("Player") >= 0 ? LayerMask.NameToLayer("Player") : 0;
        go.tag   = "Player";

        
        var pivot = new GameObject("CameraPivot").transform;
        pivot.SetParent(go.transform, false);
        pivot.localPosition = new Vector3(0, 0.7f, 0);
        pivot.gameObject.SetActive(false);

        
        pivot.gameObject.AddComponent<CameraShake>();

        
        var camGo = new GameObject("PlayerCamera");
        camGo.transform.SetParent(pivot, false);
        camGo.transform.localPosition = new Vector3(0.4f, 0.2f, -3.5f);
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView  = 65f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane  = 800f;
        camGo.AddComponent<AudioListener>();
        camGo.SetActive(false);

        
        go.AddComponent<NetworkObject>();
        go.AddComponent<OwnerNetworkTransform>();

        
        var ctrl = go.AddComponent<NetworkPlayerController>();
        var ctrlSO = new SerializedObject(ctrl);
        ctrlSO.FindProperty("cameraPivot").objectReferenceValue = pivot;
        ctrlSO.FindProperty("playerCamera").objectReferenceValue = cam;
        // Unwired LayerMask = 0 → ground check never passed → jump dead.
        ctrlSO.FindProperty("groundMask").intValue = -1;   // Everything
        ctrlSO.ApplyModifiedPropertiesWithoutUndo();

        go.AddComponent<NetworkHealth>();
        go.AddComponent<NetworkWeapon>();
        var weapSO = new SerializedObject(go.GetComponent<NetworkWeapon>());
        weapSO.ApplyModifiedPropertiesWithoutUndo();

        go.AddComponent<PlayerInventory>();
        go.AddComponent<PlayerStats>();
        go.AddComponent<SpectatorController>();

        
        
        go.AddComponent<PlayerAnimatorController>();
        
        go.AddComponent<BloodEffect>();
        
        go.AddComponent<NameTag>();
        
        go.AddComponent<PingDisplay>();

        
        var muzzleGo = new GameObject("MuzzlePoint");
        muzzleGo.transform.SetParent(go.transform, false);
        muzzleGo.transform.localPosition = new Vector3(0f, 0.9f, 1.2f);
        muzzleGo.AddComponent<MuzzleFlash>();

        
        string path = PrefabFolder + "/NetworkPlayer.prefab";
        var prefab  = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return prefab;
    }

    
    
    
    private static GameObject CreateLootPrefab(string name, LootType type, int amount, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
        SetTexture(go, "Wood", color, 1f, 1f);   // tinted wood keeps loot colours readable

        
        var col = go.GetComponent<BoxCollider>();
        col.isTrigger = true;
        col.size      = new Vector3(2f, 2f, 2f);

        go.AddComponent<NetworkObject>();
        var pickup = go.AddComponent<NetworkLootPickup>();
        var pSO = new SerializedObject(pickup);
        pSO.FindProperty("lootType").enumValueIndex = (int)type;
        pSO.FindProperty("amount").intValue         = amount;
        pSO.ApplyModifiedPropertiesWithoutUndo();

        string path   = PrefabFolder + "/" + name + ".prefab";
        var    prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return prefab;
    }

    
    
    
    private static RectTransform CreatePanel(Transform parent, string name,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size, Color bg)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin        = anchorMin;
        rt.anchorMax        = anchorMax;
        rt.pivot            = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta        = size;
        go.GetComponent<Image>().color = bg;
        return rt;
    }

    private static TMP_Text CreateText(Transform parent, string name, string value, Vector2 pos, float size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta        = new Vector2(600, 40);
        rt.anchoredPosition = pos;
        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text      = value;
        tmp.fontSize  = size;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color     = Color.white;
        tmp.raycastTarget = false;   // HUD text must never swallow taps
        return tmp;
    }

    private static Slider CreateSlider(Transform parent, string name, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Slider));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta        = new Vector2(220, 20);
        rt.anchoredPosition = pos;
        var slider = go.GetComponent<Slider>();
        slider.minValue  = 0;
        slider.maxValue  = 1;
        slider.value     = 1;

        var bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(go.transform, false);
        var bgRT = bg.GetComponent<RectTransform>();
        bgRT.anchorMin = Vector2.zero; bgRT.anchorMax = Vector2.one;
        bgRT.sizeDelta = Vector2.zero;
        bg.GetComponent<Image>().color = new Color(0.2f,0.2f,0.2f,0.8f);

        var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fill.transform.SetParent(go.transform, false);
        var fillRT = fill.GetComponent<RectTransform>();
        fillRT.anchorMin = Vector2.zero; fillRT.anchorMax = new Vector2(1,1);
        fillRT.sizeDelta = Vector2.zero;
        fill.GetComponent<Image>().color = new Color(0.1f, 0.9f, 0.2f);
        slider.fillRect = fillRT;

        return slider;
    }

    private static TMP_InputField CreateInput(Transform parent, string name, string placeholder, Vector2 pos)
    {
        var root = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
        root.transform.SetParent(parent, false);
        var rt = root.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(380, 36); rt.anchoredPosition = pos;
        root.GetComponent<Image>().color = Color.white;

        var text = CreateText(root.transform, "Text", "", Vector2.zero, 20);
        var textRT = text.GetComponent<RectTransform>();
        textRT.anchorMin = Vector2.zero; textRT.anchorMax = Vector2.one;
        textRT.offsetMin = new Vector2(8,2); textRT.offsetMax = new Vector2(-8,-2);
        text.color = Color.black;

        var ph = CreateText(root.transform, "Placeholder", placeholder, Vector2.zero, 18);
        ph.color = Color.gray;
        var phRT = ph.GetComponent<RectTransform>();
        phRT.anchorMin = Vector2.zero; phRT.anchorMax = Vector2.one;
        phRT.offsetMin = new Vector2(8,2); phRT.offsetMax = new Vector2(-8,-2);

        var input = root.GetComponent<TMP_InputField>();
        input.textComponent = text;
        input.placeholder   = ph;
        return input;
    }

    private static Button CreateButton(Transform parent, string name, string label, Vector2 pos,
        UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(170, 40); rt.anchoredPosition = pos;
        go.GetComponent<Image>().color = new Color(0.1f, 0.42f, 0.22f);
        CreateText(go.transform, "Label", label, Vector2.zero, 20);
        var labelRT = go.transform.Find("Label").GetComponent<RectTransform>();
        labelRT.anchorMin = Vector2.zero; labelRT.anchorMax = Vector2.one;
        labelRT.offsetMin = Vector2.zero; labelRT.offsetMax = Vector2.zero;
        var btn = go.GetComponent<Button>();
        if (onClick != null) btn.onClick.AddListener(onClick);
        return btn;
    }

    
    
    
    private static void SetColor(GameObject go, Color c)
    {
        var rend = go.GetComponent<Renderer>();
        if (rend == null) return;
        var mat  = new Material(Shader.Find("Standard") ?? Shader.Find("Diffuse"));
        mat.color = c;
        if (c.a < 1f) SetTransparent(mat);
        rend.sharedMaterial = mat;
    }

    /// <summary>Material with an optional generated texture (tint multiplies it).</summary>
    private static Material BuildMaterial(string file, Color tint,
        float tileX = 1f, float tileY = 1f)
    {
        var mat = new Material(Shader.Find("Standard") ?? Shader.Find("Diffuse"));
        if (!string.IsNullOrEmpty(file))
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(
                $"{BattlegroundX.EditorTools.TextureGenerator.Dir}/{file}.png");
            if (tex != null)
            {
                mat.mainTexture      = tex;
                mat.mainTextureScale = new Vector2(tileX, tileY);
            }
        }
        mat.color = tint;
        return mat;
    }

    /// <summary>Apply a generated texture with a tint (color multiplies the texture).</summary>
    private static void SetTexture(GameObject go, string file, Color tint,
        float tileX = 1f, float tileY = 1f)
    {
        var rend = go.GetComponent<Renderer>();
        if (rend == null) return;
        var mat = BuildMaterial(file, tint, tileX, tileY);
        if (tint.a < 1f) SetTransparent(mat);
        rend.sharedMaterial = mat;
    }

    /// <summary>Visual-only primitive child (no collider) for character models.</summary>
    private static GameObject AddPart(Transform parent, PrimitiveType type, string name,
        Vector3 localPos, Vector3 localScale, Vector3 localEuler, Material mat)
    {
        var p = GameObject.CreatePrimitive(type);
        p.name = name;
        p.transform.SetParent(parent, false);
        p.transform.localPosition  = localPos;
        p.transform.localScale     = localScale;
        p.transform.localEulerAngles = localEuler;
        var r = p.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
        var col = p.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);   // CharacterController is the hitbox
        p.layer = LayerMask.NameToLayer("Player") >= 0 ? LayerMask.NameToLayer("Player") : 0;
        return p;
    }

    /// <summary>Scale the imported model to the given height and drop its
    /// feet onto the parent's ground plane (parent sits at the origin here).</summary>
    private static void NormalizeModelHeight(GameObject model, float target)
    {
        var rends = model.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) return;
        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
        if (b.size.y < 1e-4f) return;

        model.transform.localScale = Vector3.one * (target / b.size.y);

        rends = model.GetComponentsInChildren<Renderer>();
        b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
        var lp = model.transform.localPosition;
        lp.y -= b.min.y;
        model.transform.localPosition = lp;
    }

    /// <summary>Copy the model's animation clips with curve paths re-prefixed
    /// so the ROOT Animator can drive bones living under the model child.</summary>
    private static void SaveRemappedClips(GameObject srcPrefab, string pathPrefix)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Models/Clips"))
            AssetDatabase.CreateFolder("Assets/Models", "Clips");

        string srcPath = AssetDatabase.GetAssetPath(srcPrefab);
        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(srcPath))
        {
            var src = obj as AnimationClip;
            if (src == null || src.name.StartsWith("__preview__")) continue;

            string outPath = "Assets/Models/Clips/" + src.name + ".anim";
            AssetDatabase.DeleteAsset(outPath);   // idempotent rebuild

            var dup = Object.Instantiate(src);
            dup.name = src.name;
            dup.hideFlags = HideFlags.None;

            var srcBindings = AnimationUtility.GetCurveBindings(src);
            var newBindings = new EditorCurveBinding[srcBindings.Length];
            var curves      = new AnimationCurve[srcBindings.Length];
            for (int i = 0; i < srcBindings.Length; i++)
            {
                var b = srcBindings[i];
                b.path = string.IsNullOrEmpty(b.path) ? pathPrefix : pathPrefix + "/" + b.path;
                newBindings[i] = b;
                curves[i]      = AnimationUtility.GetEditorCurve(src, srcBindings[i]);
            }
            AnimationUtility.SetEditorCurves(dup, newBindings, curves);

            AssetDatabase.CreateAsset(dup, outPath);
        }
    }

    /// <summary>Attach the M4A1 (if fetched by CI) to the right-hand bone.</summary>
    private static void AttachWeapon(GameObject model)
    {
        if (!System.IO.File.Exists("Assets/Models/M4A1.glb")) return;
        var weaponPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/M4A1.glb");
        if (weaponPrefab == null) return;

        Transform hand = null;
        foreach (var t in model.GetComponentsInChildren<Transform>())
            if (t.name.EndsWith("RightHand")) { hand = t; break; }
        if (hand == null)
        {
            Debug.LogWarning("[BattlegroundX] RightHand bone not found — weapon skipped.");
            return;
        }

        var weapon = (GameObject)PrefabUtility.InstantiatePrefab(weaponPrefab);
        weapon.name = "Weapon_M4A1";
        weapon.transform.SetParent(hand, false);

        foreach (var c in weapon.GetComponentsInChildren<Collider>())
            Object.DestroyImmediate(c);
        var weaponAnim = weapon.GetComponent<Animator>();
        if (weaponAnim != null) Object.DestroyImmediate(weaponAnim);

        // Longest side ≈ 0.85 m regardless of source units.
        var rends = weapon.GetComponentsInChildren<Renderer>();
        if (rends.Length > 0)
        {
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (maxDim > 1e-4f)
                weapon.transform.localScale = Vector3.one * (0.85f / maxDim);
        }

        // Grip tune for the Mixamo right hand (blind first pass).
        weapon.transform.localPosition = new Vector3(0.02f, 0f, 0.06f);
        weapon.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
    }

    /// <summary>Pin a RectTransform to a corner/edge anchor so it can never
    /// leave the screen on any aspect ratio (offsets are in canvas units
    /// measured from that anchor).</summary>
    private static RectTransform AnchorTo(RectTransform rt, Vector2 anchor, Vector2 pos)
    {
        rt.anchorMin        = anchor;
        rt.anchorMax        = anchor;
        rt.pivot            = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        return rt;
    }

    private static void SetTransparent(Material mat)
    {
        mat.SetFloat("_Mode", 3);
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite",   0);
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = 3000;
    }

    
    
    
    private static void BuildVFXManager()
    {
        
        
        var existing = Object.FindObjectOfType<VFXManager>();
        if (existing == null)
        {
            var go = new GameObject("VFXManager");
            go.AddComponent<VFXManager>();
        }
    }

    
    
    
    private static void BuildMinimap()
    {
        
        var mmGo = new GameObject("MinimapSystem");
        var mmCtrl = mmGo.AddComponent<MinimapController>();

        
        var rawImage = Object.FindObjectOfType<RawImage>();
        
        var mmImageGo = GameObject.Find("MinimapImage");
        if (mmImageGo != null)
        {
            var ri = mmImageGo.GetComponent<RawImage>();
            if (ri != null)
            {
                var so = new SerializedObject(mmCtrl);
                so.FindProperty("hudMinimapImage").objectReferenceValue = ri;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        
        mmGo.AddComponent<MinimapSafeZoneRing>();
    }

    
    
    
    private static void WireAnimatorControllerIntoPrefab(AnimatorController ctrl)
    {
        if (ctrl == null) return;

        string prefabPath = PrefabFolder + "/NetworkPlayer.prefab";
        var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefabAsset == null)
        {
            Debug.LogWarning("[BattlegroundX] NetworkPlayer prefab not found — cannot wire Animator.");
            return;
        }

        
        using (var scope = new PrefabUtility.EditPrefabContentsScope(prefabPath))
        {
            var root = scope.prefabContentsRoot;

            
            var anim = root.GetComponent<Animator>();
            if (anim == null) anim = root.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion           = false;
            anim.updateMode                = AnimatorUpdateMode.Normal;
            anim.cullingMode               = AnimatorCullingMode.AlwaysAnimate;
        }

        AssetDatabase.SaveAssets();
        Debug.Log("[BattlegroundX] Animator Controller wired into NetworkPlayer prefab.");
    }

    
    private static void EnsureFolders()
    {
        foreach (var path in new[] { PrefabFolder, SceneFolder, MatFolder, AnimFolder,
            "Assets/Scripts/Audio", "Assets/Scripts/Data" })
        {
            if (AssetDatabase.IsValidFolder(path)) continue;
            string parent = Path.GetDirectoryName(path)?.Replace("\\", "/") ?? "Assets";
            string folder = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) AssetDatabase.CreateFolder(
                Path.GetDirectoryName(parent)?.Replace("\\","/") ?? "Assets",
                Path.GetFileName(parent));
            AssetDatabase.CreateFolder(parent, folder);
        }
    }
}