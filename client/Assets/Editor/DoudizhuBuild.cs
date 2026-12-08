using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Doudizhu.Editor
{
    /// <summary>
    /// Windows 构建入口：编辑器菜单与团结引擎命令行共用。
    /// 命令行示例：
    /// Tuanjie.exe -batchmode -quit -projectPath D:\my\code\doudizhu\client
    ///   -executeMethod Doudizhu.Editor.DoudizhuBuild.BuildWindowsCommandLine
    ///   -output D:\my\code\doudizhu\client\Builds\Windows\Doudizhu.exe
    /// </summary>
    public static class DoudizhuBuild
    {
        private const string DefaultOutput = "Builds/Windows/Doudizhu.exe";

        [MenuItem("Doudizhu/Build Windows x64")]
        public static void BuildWindowsMenu()
        {
            Build(DefaultOutput);
        }

        public static void BuildWindowsCommandLine()
        {
            string output = GetArgument("-output");
            if (string.IsNullOrEmpty(output)) output = DefaultOutput;

            bool success = Build(output);
            if (!success && Application.isBatchMode)
            {
                EditorApplication.Exit(1);
            }
        }

        private static bool Build(string output)
        {
            ProjectSetup.EnsureScene();

            string directory = Path.GetDirectoryName(Path.GetFullPath(output));
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log("[Doudizhu] 构建成功：" + output + "，大小 " + summary.totalSize + " 字节");
                return true;
            }

            Debug.LogError("[Doudizhu] 构建失败：" + summary.result + "，错误 " + summary.totalErrors + " 个");
            return false;
        }

        private static string GetArgument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name) return args[i + 1];
            }
            return null;
        }
    }
}
