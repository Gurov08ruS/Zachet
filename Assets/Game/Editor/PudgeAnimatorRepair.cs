using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Zachet.Menu.Editor
{
    /// <summary>
    /// Explicit Editor utility to rebuild Pudge.controller from all PudgeWars animation FBXs
    /// and verify that Pudge.prefab references the AnimatorController and Avatar.
    /// </summary>
    public static class PudgeAnimatorRepair
    {
        public const string PudgeFolder = "Assets/Game/Resources/PudgeWars/Characters/Pudge";
        public const string AnimationsFolder = PudgeFolder + "/Animations";
        public const string ControllerPath = PudgeFolder + "/Pudge.controller";
        public const string PrefabPath = PudgeFolder + "/Pudge.prefab";
        public const string ModelPath = PudgeFolder + "/Pudge.fbx";

        public static void EnsurePudgeAnimatorReady()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var prefabAnim = prefab ? prefab.GetComponentInChildren<Animator>(true) : null;
            if (controller && controller.animationClips != null && controller.animationClips.Length >= 10 &&
                prefabAnim && prefabAnim.runtimeAnimatorController == controller)
            {
                return;
            }
            RebuildPudgeAnimator();
        }

        [MenuItem("Zachet/Rebuild Pudge Animator from PudgeWars")]
        public static void RebuildPudgeAnimator()
        {
            var clips = LoadAllPudgeClips();
            if (clips.Count == 0)
            {
                Debug.LogError("No AnimationClips found under " + AnimationsFolder);
                return;
            }

            if (File.Exists(ControllerPath))
                AssetDatabase.DeleteAsset(ControllerPath);

            var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            var sm = controller.layers[0].stateMachine;

            AnimatorState idleState = null;
            int idx = 0;
            foreach (var clip in clips)
            {
                string stateName = NormalizeStateName(clip.name);
                var state = sm.AddState(stateName, new Vector3(300f + (idx % 3) * 220f, (idx / 3) * 60f, 0f));
                state.motion = clip;
                if (stateName == "Idle" || idleState == null && stateName.ToLowerInvariant().Contains("idle"))
                    idleState = state;
                idx++;
            }

            if (idleState != null)
                sm.defaultState = idleState;

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefabAsset)
            {
                var root = PrefabUtility.LoadPrefabContents(PrefabPath);
                try
                {
                    var animator = root.GetComponentInChildren<Animator>(true);
                    if (!animator) animator = root.AddComponent<Animator>();
                    animator.runtimeAnimatorController = controller;
                    animator.applyRootMotion = false;
                    if (!animator.avatar)
                    {
                        var modelAvatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
                        if (modelAvatar) animator.avatar = modelAvatar;
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"Rebuilt Pudge.controller with {clips.Count} clips and bound to Pudge.prefab.");
        }

        static List<AnimationClip> LoadAllPudgeClips()
        {
            var result = new List<AnimationClip>();
            var guids = AssetDatabase.FindAssets("t:AnimationClip", new[] { AnimationsFolder });
            var seenNames = new HashSet<string>();

            for (int i = 0; i < guids.Length; i++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                var subAssets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
                for (int j = 0; j < subAssets.Length; j++)
                {
                    if (!(subAssets[j] is AnimationClip clip)) continue;
                    if (clip.name.StartsWith("__preview__")) continue;
                    string key = NormalizeStateName(clip.name);
                    if (seenNames.Add(key))
                        result.Add(clip);
                }
            }

            return result.OrderBy(c => c.name).ToList();
        }

        static string NormalizeStateName(string clipName)
        {
            if (string.IsNullOrEmpty(clipName)) return "Clip";
            return clipName.StartsWith("Pudge@") ? clipName.Substring("Pudge@".Length) : clipName;
        }
    }
}
