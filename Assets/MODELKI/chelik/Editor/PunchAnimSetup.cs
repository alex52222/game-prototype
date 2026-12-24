using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

[InitializeOnLoad]
public static class PunchAnimSetup
{
    private const string BlobFbxPath = "Assets/MODELKI/chelik/Blob.fbx";
    private const string ControllerPath = "Assets/MODELKI/chelik/Blob.controller";
    private const string ClipPath = "Assets/MODELKI/chelik/Punch.anim";

    static PunchAnimSetup()
    {
        EditorApplication.delayCall += SetupIfNeeded;
    }

    private static void SetupIfNeeded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        AnimationClip existingClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
        AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);

        bool needsClip = existingClip == null || IsClipOutdated(existingClip);
        bool needsControllerWire = ctrl != null &&
            (!ctrl.parameters.Any(p => p.name == "Punch") ||
             !ctrl.layers[0].stateMachine.states.Any(s => s.state.name == "Punch"));

        if (needsClip || needsControllerWire)
        {
            CreateAndWirePunch();
        }
    }

    private static bool IsClipOutdated(AnimationClip clip)
    {
        // Проверяем, что правая рука в момент удара поднята достаточно высоко (видна от 1-го лица)
        var binding = EditorCurveBinding.FloatCurve("", typeof(Animator), "Right Arm Down-Up");
        AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
        if (curve == null || curve.length < 4)
            return true;

        return curve.Evaluate(0.18f) < 0.35f;
    }

    [MenuItem("Tools/Setup Punch Animation")]
    public static void CreateAndWirePunch()
    {
        AnimationClip idleClip = AssetDatabase.LoadAllAssetsAtPath(BlobFbxPath)
            .OfType<AnimationClip>()
            .FirstOrDefault(c => c.name == "Idle");

        var baseValues = new Dictionary<string, float>();
        if (idleClip != null)
        {
            foreach (var binding in AnimationUtility.GetCurveBindings(idleClip))
            {
                if (binding.type != typeof(Animator) || !string.IsNullOrEmpty(binding.path))
                    continue;

                AnimationCurve src = AnimationUtility.GetEditorCurve(idleClip, binding);
                if (src != null && src.length > 0)
                {
                    baseValues[binding.propertyName] = src.Evaluate(0f);
                }
            }
        }

        // 4 ключа: 0.00 (стойка) -> 0.08 (высокий замах) -> 0.18 (удар на уровне глаз вперёд) -> 0.42 (возврат)
        const float t0 = 0.00f;
        const float t1 = 0.08f;
        const float t2 = 0.18f;
        const float t3 = 0.42f;

        var punchMuscles = new Dictionary<string, (float fallbackRest, float windup, float strike)>
        {
            { "Spine Front-Back",          ( 0.00f, -0.05f,  0.26f) },
            { "Spine Twist Left-Right",    ( 0.00f,  0.30f, -0.45f) },
            { "Chest Front-Back",          ( 0.00f, -0.04f,  0.22f) },
            { "Chest Twist Left-Right",    ( 0.00f,  0.40f, -0.60f) },

            // Высокий замах и прямой выпад на уровне камеры, чтобы кулак и предплечье были отлично видны от 1-го лица
            { "Right Shoulder Down-Up",    ( 0.00f,  0.45f,  0.80f) },
            { "Right Shoulder Front-Back", ( 0.00f, -0.25f,  1.00f) },
            { "Right Arm Down-Up",         (-0.48f,  0.25f,  0.55f) },
            { "Right Arm Front-Back",      ( 0.12f,  0.20f,  1.00f) },
            { "Right Arm Twist In-Out",    ( 0.22f, -0.20f,  0.35f) },
            { "Right Forearm Stretch",     ( 0.69f, -0.80f,  1.00f) },

            { "Left Shoulder Front-Back",  ( 0.00f,  0.20f, -0.35f) },
            { "Left Arm Down-Up",          (-0.48f, -0.15f, -0.30f) },
            { "Left Arm Front-Back",       ( 0.12f,  0.40f, -0.15f) },
            { "Left Forearm Stretch",      ( 0.69f, -0.55f, -0.60f) },
        };

        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
        bool isNew = clip == null;
        if (isNew)
        {
            clip = new AnimationClip { name = "Punch" };
        }
        else
        {
            clip.ClearCurves();
        }

        clip.frameRate = 60f;

        // Базовые кривые из Idle (ноги, таз, голова) держим статично в позе стойки
        foreach (var kv in baseValues)
        {
            if (punchMuscles.ContainsKey(kv.Key))
                continue;

            var flat = new AnimationCurve(
                new Keyframe(t0, kv.Value),
                new Keyframe(t3, kv.Value)
            );
            AnimationUtility.SetEditorCurve(
                clip,
                EditorCurveBinding.FloatCurve("", typeof(Animator), kv.Key),
                flat
            );
        }

        // 4 ключевых кадра удара для корпуса и рук
        foreach (var kv in punchMuscles)
        {
            float rest = baseValues.TryGetValue(kv.Key, out float sampled) ? sampled : kv.Value.fallbackRest;
            var curve = new AnimationCurve(
                new Keyframe(t0, rest),
                new Keyframe(t1, kv.Value.windup),
                new Keyframe(t2, kv.Value.strike),
                new Keyframe(t3, rest)
            );

            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            }

            AnimationUtility.SetEditorCurve(
                clip,
                EditorCurveBinding.FloatCurve("", typeof(Animator), kv.Key),
                curve
            );
        }

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        settings.keepOriginalOrientation = true;
        settings.keepOriginalPositionY = true;
        settings.keepOriginalPositionXZ = true;
        settings.loopBlendOrientation = true;
        settings.loopBlendPositionY = true;
        settings.loopBlendPositionXZ = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        if (isNew)
        {
            AssetDatabase.CreateAsset(clip, ClipPath);
        }
        else
        {
            EditorUtility.SetDirty(clip);
        }

        WireController(clip);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[PunchAnimSetup] Punch.anim обновлён (высокий удар, видимый от 1-го лица).");
    }

    private static void WireController(AnimationClip punchClip)
    {
        AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (ctrl == null)
        {
            Debug.LogWarning("[PunchAnimSetup] Blob.controller не найден: " + ControllerPath);
            return;
        }

        if (!ctrl.parameters.Any(p => p.name == "Punch"))
        {
            ctrl.AddParameter("Punch", AnimatorControllerParameterType.Trigger);
        }

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
        AnimatorState moveState = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Move") ?? sm.defaultState;
        AnimatorState punchState = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Punch");

        if (punchState == null)
        {
            punchState = sm.AddState("Punch", new Vector3(375f, 325f, 0f));
        }

        punchState.motion = punchClip;
        punchState.writeDefaultValues = true;

        bool hasAnyTransition = sm.anyStateTransitions.Any(t =>
            t.destinationState == punchState &&
            t.conditions.Any(c => c.parameter == "Punch"));

        if (!hasAnyTransition)
        {
            AnimatorStateTransition enter = sm.AddAnyStateTransition(punchState);
            enter.AddCondition(AnimatorConditionMode.If, 0f, "Punch");
            enter.hasExitTime = false;
            enter.duration = 0.05f;
            enter.canTransitionToSelf = false;
        }

        if (moveState != null && !punchState.transitions.Any(t => t.destinationState == moveState))
        {
            AnimatorStateTransition back = punchState.AddTransition(moveState);
            back.hasExitTime = true;
            back.exitTime = 0.85f;
            back.duration = 0.12f;
        }

        EditorUtility.SetDirty(ctrl);
    }
}
