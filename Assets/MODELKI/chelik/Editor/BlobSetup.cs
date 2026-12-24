using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public class BlobImport : AssetPostprocessor
{
    bool IsBlob => assetPath.EndsWith("/Blob.fbx");

    void OnPreprocessModel()
    {
        if (!IsBlob) return;
        var m = (ModelImporter)assetImporter;
        m.animationType = ModelImporterAnimationType.Human;
        m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
    }

    void OnPreprocessAnimation()
    {
        if (!IsBlob) return;
        var m = (ModelImporter)assetImporter;
        var clips = m.defaultClipAnimations;
        foreach (var c in clips)
        {
            c.name = c.name.Split('|').Last();
            c.loopTime = c.name == "Idle" || c.name == "Cheer" || c.name == "Walk" || c.name == "Run";
            c.lockRootRotation = true;
            c.keepOriginalOrientation = true;
            c.lockRootPositionXZ = true;
            c.keepOriginalPositionXZ = true;
            c.lockRootHeightY = c.name != "Jump";
            c.keepOriginalPositionY = true;
        }
        m.clipAnimations = clips;
    }
}

public static class BlobBuilder
{
    [MenuItem("Tools/Create Blob")]
    static void Create()
    {
        var guid = AssetDatabase.FindAssets("Blob t:Model").FirstOrDefault(
            g => AssetDatabase.GUIDToAssetPath(g).EndsWith("/Blob.fbx"));
        if (guid == null) { Debug.LogError("Blob.fbx not found"); return; }
        var path = AssetDatabase.GUIDToAssetPath(guid);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var dir = path.Substring(0, path.LastIndexOf('/'));

        var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__")).ToDictionary(c => c.name);

        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(dir + "/Blob.controller");
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        foreach (var p in new[] { "Cheer", "Wave", "Jump", "Die" })
            ctrl.AddParameter(p, AnimatorControllerParameterType.Trigger);

        BlendTree tree;
        var move = ctrl.CreateBlendTreeInController("Move", out tree);
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        tree.AddChild(clips["Idle"], 0f);
        tree.AddChild(clips["Walk"], 2f);
        tree.AddChild(clips["Run"], 5f);

        var sm = ctrl.layers[0].stateMachine;
        sm.defaultState = move;
        foreach (var n in new[] { "Cheer", "Wave", "Jump", "Death" })
        {
            var s = sm.AddState(n);
            s.motion = clips[n];
            var t = sm.AddAnyStateTransition(s);
            t.AddCondition(AnimatorConditionMode.If, 0, n == "Death" ? "Die" : n);
            t.duration = 0.1f;
            t.canTransitionToSelf = false;
            if (n == "Death") continue;
            var back = s.AddTransition(move);
            if (n == "Cheer")
            {
                back.hasExitTime = false;
                back.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
                continue;
            }
            back.hasExitTime = true;
            back.exitTime = 0.9f;
            back.duration = 0.1f;
        }

        var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        var mat = new Material(pipeline != null ? pipeline.defaultMaterial.shader : Shader.Find("Standard"));
        mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/Skin_Casual.png");
        AssetDatabase.CreateAsset(mat, dir + "/BlobMat.mat");

        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
        var anim = go.GetComponent<Animator>();
        anim.runtimeAnimatorController = ctrl;
        anim.applyRootMotion = false;
        var cc = go.AddComponent<CharacterController>();
        cc.center = new Vector3(0, 0.83f, 0);
        cc.height = 1.64f;
        cc.radius = 0.28f;
        // go.AddComponent<BlobController>();
        PrefabUtility.SaveAsPrefabAssetAndConnect(go, dir + "/Blob.prefab", InteractionMode.AutomatedAction);
        Selection.activeGameObject = go;
        Debug.Log("Blob ready: WASD, Shift, Space, 1 cheer, 2 wave");
    }
}
