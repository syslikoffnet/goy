using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class AnimatorControllerGenerator
{
    private const string OutputPath = "Assets/Animations/NetworkPlayer.controller";

    [MenuItem("Tools/Battleground X/Generate Animator Controller")]
    public static AnimatorController Generate()
    {
        
        if (!AssetDatabase.IsValidFolder("Assets/Animations"))
            AssetDatabase.CreateFolder("Assets", "Animations");

        
        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(OutputPath);

        
        ctrl.AddParameter("Speed",       AnimatorControllerParameterType.Float);
        ctrl.AddParameter("IsCrouching", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("IsAiming",    AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("IsGrounded",  AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("IsDead",      AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("Fire",        AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Reload",      AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("Jump",        AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("TakeDamage",  AnimatorControllerParameterType.Trigger);
        ctrl.AddParameter("WeaponIndex", AnimatorControllerParameterType.Int);

        
        var root = ctrl.layers[0].stateMachine;

        
        var idle    = root.AddState("Idle",          new Vector3(300,   0, 0));
        var walk    = root.AddState("Walk",          new Vector3(500, -80, 0));
        var run     = root.AddState("Run",           new Vector3(500,   0, 0));
        var sprint  = root.AddState("Sprint",        new Vector3(500,  80, 0));
        var crouch  = root.AddState("Crouch_Idle",   new Vector3(300, -160, 0));
        var crWalk  = root.AddState("Crouch_Walk",   new Vector3(500, -160, 0));
        var jump    = root.AddState("Jump",          new Vector3(300, 160, 0));
        var airFall = root.AddState("AirFall",       new Vector3(500, 160, 0));
        var fire    = root.AddState("Fire",          new Vector3(700,   0, 0));
        var reload  = root.AddState("Reload",        new Vector3(700, -80, 0));
        var damage  = root.AddState("TakeDamage",    new Vector3(700,  80, 0));
        var dead    = root.AddState("Dead",          new Vector3(700, 160, 0));

        root.defaultState = idle;

        // Real locomotion clips (remapped copies saved by the scene generator
        // from Assets/Models/Soldier.glb). Missing clips leave the state empty.
        AssignClip(root, "Idle",        "Idle");
        AssignClip(root, "Walk",        "Walk");
        AssignClip(root, "Run",         "Run");
        AssignClip(root, "Sprint",      "Run");
        AssignClip(root, "Crouch_Idle", "Idle");
        AssignClip(root, "Crouch_Walk", "Walk");


        
        AddTransition(idle, walk, "Speed", AnimatorConditionMode.Greater, 0.5f);
        
        AddTransition(walk, idle, "Speed", AnimatorConditionMode.Less, 0.5f);
        
        AddTransition(walk, run, "Speed", AnimatorConditionMode.Greater, 1.5f);
        
        AddTransition(run, walk, "Speed", AnimatorConditionMode.Less, 1.5f);
        
        AddTransition(run, sprint, "Speed", AnimatorConditionMode.Greater, 2.5f);
        
        AddTransition(sprint, run, "Speed", AnimatorConditionMode.Less, 2.5f);

        
        AddAnyTransition(root, crouch, "IsCrouching", true, hasExitTime: false);
        AddTransition(crouch, idle,  "IsCrouching", false, hasExitTime: false);
        AddTransition(crouch, crWalk,"Speed", AnimatorConditionMode.Greater, 0.3f);
        AddTransition(crWalk, crouch,"Speed", AnimatorConditionMode.Less,    0.3f);

        
        AddTriggerTransition(idle,   jump, "Jump");
        AddTriggerTransition(walk,   jump, "Jump");
        AddTriggerTransition(run,    jump, "Jump");
        AddTriggerTransition(sprint, jump, "Jump");
        
        var jToFall = jump.AddTransition(airFall);
        jToFall.hasExitTime = true;
        jToFall.exitTime    = 0.4f;
        
        AddTransition(airFall, idle, "IsGrounded", true);

        
        AddTriggerAnyTransition(root, fire,   "Fire");
        var fireExit = fire.AddTransition(idle);
        fireExit.hasExitTime = true; fireExit.exitTime = 1f;

        
        AddTriggerAnyTransition(root, reload, "Reload");
        var reloadExit = reload.AddTransition(idle);
        reloadExit.hasExitTime = true; reloadExit.exitTime = 1f;

        
        AddTriggerAnyTransition(root, damage, "TakeDamage");
        var dmgExit = damage.AddTransition(idle);
        dmgExit.hasExitTime = true; dmgExit.exitTime = 1f;

        
        AddAnyTransition(root, dead, "IsDead", true, hasExitTime: false);

        
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[BattlegroundX] Animator Controller generated at: " + OutputPath);
        EditorUtility.DisplayDialog("Animator Controller",
            "Generated at:\n" + OutputPath +
            "\n\nAssign motion clips to each state in the Animator window.\n" +
            "The controller is already wired into the NetworkPlayer prefab by the Scene Generator.",
            "OK");

        return ctrl;
    }

    

    private static void AddTransition(AnimatorState from, AnimatorState to,
        string param, AnimatorConditionMode mode, float threshold)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration    = 0.1f;
        t.AddCondition(mode, threshold, param);
    }

    private static void AddTransition(AnimatorState from, AnimatorState to,
        string boolParam, bool value, bool hasExitTime = false)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = hasExitTime;
        t.duration    = 0.1f;
        t.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, boolParam);
    }

    private static void AddTriggerTransition(AnimatorState from, AnimatorState to, string trigger)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration    = 0.05f;
        t.AddCondition(AnimatorConditionMode.If, 0, trigger);
    }

    private static void AddAnyTransition(AnimatorStateMachine sm, AnimatorState to,
        string boolParam, bool value, bool hasExitTime)
    {
        var t = sm.AddAnyStateTransition(to);
        t.hasExitTime  = hasExitTime;
        t.duration     = 0.1f;
        t.canTransitionToSelf = false;
        t.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, boolParam);
    }

    private static void AddTriggerAnyTransition(AnimatorStateMachine sm, AnimatorState to, string trigger)
    {
        var t = sm.AddAnyStateTransition(to);
        t.hasExitTime         = false;
        t.duration            = 0.05f;
        t.canTransitionToSelf = false;
        t.AddCondition(AnimatorConditionMode.If, 0, trigger);
    }

    private static void AssignClip(AnimatorStateMachine sm, string stateName, string clipName)
    {
        // AnimatorStateMachine has no FindState in Unity 2022 — scan children.
        AnimatorState state = null;
        foreach (var child in sm.states)
            if (child.state.name == stateName) { state = child.state; break; }
        if (state == null) return;
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(
            "Assets/Models/Clips/" + clipName + ".anim");
        if (clip != null) state.motion = clip;
        else Debug.LogWarning("[BattlegroundX] Clip not found: " + clipName);
    }
}