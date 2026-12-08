using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Doudizhu.Editor
{
    /// <summary>
    /// 工程初始化：自动创建主场景并挂载 GameBootstrap，同时写入 Build Settings。
    /// 菜单：Doudizhu/Setup Scene
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        private const string ScenePath = "Assets/Scenes/Main.unity";
        private const string ScenesFolder = "Assets/Scenes";
        private const string BootstrapName = "GameBootstrap";

        static ProjectSetup()
        {
            EditorApplication.delayCall += AutoSetup;
        }

        [MenuItem("Doudizhu/Setup Scene")]
        public static void SetupSceneMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureScene();
        }

        /// <summary>
        /// 确保主场景存在并挂载 GameBootstrap，同时写入 Build Settings。
        /// 供菜单与命令行构建共用，不弹出保存确认。
        /// </summary>
        public static void EnsureScene()
        {
            if (File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.OpenScene(ScenePath);
                EnsureBootstrap(scene);
            }
            else
            {
                CreateScene();
            }

            EnsureBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Doudizhu] 场景已就绪：" + ScenePath);
        }

        private static void AutoSetup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            if (File.Exists(ScenePath))
            {
                EnsureBuildSettings();
                return;
            }

            if (EditorSceneManager.GetActiveScene().isDirty)
            {
                Debug.Log("[Doudizhu] 当前场景有未保存修改，跳过自动创建场景。可手动执行 Doudizhu/Setup Scene。");
                return;
            }

            CreateScene();
            EnsureBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Doudizhu] 首次加载：已自动创建 " + ScenePath);
        }

        private static void CreateScene()
        {
            if (!AssetDatabase.IsValidFolder(ScenesFolder))
            {
                AssetDatabase.CreateFolder("Assets", "Scenes");
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var bootstrap = new GameObject(BootstrapName);
            bootstrap.AddComponent<GameBootstrap>();

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            if (!saved)
            {
                Debug.LogError("[Doudizhu] 保存场景失败：" + ScenePath);
            }
        }

        private static void EnsureBootstrap(Scene scene)
        {
            if (Object.FindObjectOfType<GameBootstrap>() != null) return;

            var bootstrap = new GameObject(BootstrapName);
            bootstrap.AddComponent<GameBootstrap>();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Doudizhu] 已在场景中补充 " + BootstrapName + " 物体。");
        }

        private static void EnsureBuildSettings()
        {
            if (!File.Exists(ScenePath)) return;

            var scenes = EditorBuildSettings.scenes;
            var updated = new List<EditorBuildSettingsScene>(scenes);

            for (int i = 0; i < updated.Count; i++)
            {
                if (updated[i].path != ScenePath) continue;

                if (!updated[i].enabled)
                {
                    updated[i].enabled = true;
                    EditorBuildSettings.scenes = updated.ToArray();
                }
                return;
            }

            updated.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = updated.ToArray();
        }
    }
}
