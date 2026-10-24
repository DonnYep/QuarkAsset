using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// v2 的命令行 / CI 构建入口；
    /// <para>用法：</para>
    /// <code>
    /// Unity.exe -batchmode -nographics -quit -projectPath &lt;project&gt; ^
    ///   -executeMethod Quark.Editor.V2.QuarkAssetCI.Build ^
    ///   -logFile build.log -quarkTarget Android -quarkVersion 1.0.5
    /// </code>
    /// <para>约定：成功退出码 0，并在日志中输出 <c>QUARK_BUILD_SUCCESS</c>；失败输出 <c>QUARK_BUILD_FAILED</c>。</para>
    /// </summary>
    public static class QuarkAssetCI
    {
        /// <summary>
        /// 成功标记（便于 CI 用 grep 判定，而不只依赖退出码）
        /// </summary>
        public const string SUCCESS_MARKER = "QUARK_BUILD_SUCCESS";

        /// <summary>
        /// 失败标记
        /// </summary>
        public const string FAILURE_MARKER = "QUARK_BUILD_FAILED";

        const int EXIT_CONFIG_ERROR = 1;
        const int EXIT_TARGET_UNSUPPORTED = 2;
        const int EXIT_BUILD_FAILED = 3;
        const int EXIT_EXCEPTION = 4;

        /// <summary>
        /// 命令行构建入口
        /// </summary>
        public static void Build()
        {
            int exitCode;
            try
            {
                exitCode = Run();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Debug.LogError("[QuarkCI] 构建异常：" + e.Message);
                exitCode = EXIT_EXCEPTION;
            }
            if (exitCode == 0)
                Debug.Log(SUCCESS_MARKER);
            else
                Debug.LogError(FAILURE_MARKER + " code=" + exitCode);
            //只有批处理才退出进程；在编辑器里误调用时不要把编辑器关掉
            if (Application.isBatchMode)
                EditorApplication.Exit(exitCode);
        }

        static int Run()
        {
            var args = Environment.GetCommandLineArgs();
            var settingsPath = GetArg(args, "-quarkSettings", QuarkAssetSettingsProviderV2.SETTINGS_PATH);
            var settings = AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(settingsPath);
            if (settings == null)
            {
                Debug.LogError("[QuarkCI] 找不到配置资产：" + settingsPath
                    + "。请先在编辑器里创建 Settings 并提交到版本库（" + QuarkAssetSettingsProviderV2.SETTINGS_PATH + "）。");
                return EXIT_CONFIG_ERROR;
            }

            int code;
            if (!TryApplyOverrides(args, settings, out code))
                return code;

            //目标平台必须已安装对应模块，否则 BuildAssetBundles 的产物不可用
            var group = BuildPipeline.GetBuildTargetGroup(settings.TargetPlatform);
            if (!BuildPipeline.IsBuildTargetSupported(group, settings.TargetPlatform))
            {
                Debug.LogError(string.Format("[QuarkCI] 当前 Unity 未安装平台模块：{0}（{1}）", settings.TargetPlatform, group));
                return EXIT_TARGET_UNSUPPORTED;
            }

            LogConfig(settings);
            var result = QuarkAssetBuilderV2.Build(settings, false);
            //CI 不把命令行覆盖参数写回配置资产；
            //构建过程会触发 AssetDatabase 刷新，配置对象可能已被销毁（Unity 的“假空”），这里要判空。
            if (settings != null)
            {
                try
                {
                    EditorUtility.ClearDirty(settings);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[QuarkCI] 清理配置脏标记失败（不影响构建结果）：" + e.Message);
                }
            }

            if (!result.Success)
            {
                Debug.LogError("[QuarkCI] " + result.GetSummary());
                for (int i = 0; i < result.Errors.Count; i++)
                    Debug.LogError("[QuarkCI] " + result.Errors[i]);
                return EXIT_BUILD_FAILED;
            }

            Debug.Log("[QuarkCI] " + result.GetSummary());
            Debug.Log("[QuarkCI] 随包产物：" + result.LocalOutputPath);
            if (!string.IsNullOrEmpty(result.RemoteOutputPath))
                Debug.Log("[QuarkCI] 远端产物：" + result.RemoteOutputPath);
            var reportPath = Path.Combine(QuarkAssetBuilderV2.ReportFolder, QuarkAssetBuilderV2.REPORT_FILE_NAME);
            Debug.Log("[QuarkCI] 构建报告：" + reportPath);
            CopyReport(args, reportPath);
            return 0;
        }

        static bool TryApplyOverrides(string[] args, QuarkAssetSettingsV2 settings, out int errorCode)
        {
            errorCode = EXIT_CONFIG_ERROR;

            var version = GetArg(args, "-quarkVersion", null);
            if (!string.IsNullOrEmpty(version))
                settings.BuildVersion = version;

            var internalVersion = GetArg(args, "-quarkInternalVersion", null);
            if (!string.IsNullOrEmpty(internalVersion))
            {
                int value;
                if (!int.TryParse(internalVersion, out value) || value < 0)
                {
                    Debug.LogError("[QuarkCI] -quarkInternalVersion 不是合法整数：" + internalVersion);
                    return false;
                }
                settings.InternalBuildVersion = value;
            }

            var target = GetArg(args, "-quarkTarget", null);
            if (!string.IsNullOrEmpty(target))
            {
                BuildTarget parsed;
                if (!Enum.TryParse(target, true, out parsed))
                {
                    Debug.LogError("[QuarkCI] 未知的 BuildTarget：" + target);
                    return false;
                }
                settings.TargetPlatform = parsed;
            }

            var remoteUrl = GetArg(args, "-quarkRemoteUrl", null);
            if (!string.IsNullOrEmpty(remoteUrl))
                settings.RemoteLoadUrl = remoteUrl;

            var remoteBuildPath = GetArg(args, "-quarkRemoteBuildPath", null);
            if (!string.IsNullOrEmpty(remoteBuildPath))
                settings.RemoteBuildPath = remoteBuildPath;

            var streamingRelative = GetArg(args, "-quarkStreamingRelative", null);
            if (!string.IsNullOrEmpty(streamingRelative))
                settings.StreamingAssetsRelativePath = streamingRelative;

            var compression = GetArg(args, "-quarkCompression", null);
            if (!string.IsNullOrEmpty(compression))
            {
                Quark.AssetBundleCompressType parsed;
                if (!Enum.TryParse(compression, true, out parsed))
                {
                    Debug.LogError("[QuarkCI] 未知的压缩方式：" + compression + "（可选 None/LZMA/LZ4/LZ4HC）");
                    return false;
                }
                settings.Compression = parsed;
            }

            var clean = GetArg(args, "-quarkClean", null);
            if (!string.IsNullOrEmpty(clean))
            {
                bool parsed;
                if (!bool.TryParse(clean, out parsed))
                {
                    Debug.LogError("[QuarkCI] -quarkClean 需要 true/false：" + clean);
                    return false;
                }
                settings.CleanBuild = parsed;
            }

            return true;
        }

        static void LogConfig(QuarkAssetSettingsV2 settings)
        {
            Debug.Log(string.Format("[QuarkCI] 配置：{0}", AssetDatabase.GetAssetPath(settings)));
            Debug.Log(string.Format("[QuarkCI] 版本：{0} ({1})", settings.BuildVersion, settings.InternalBuildVersion));
            Debug.Log(string.Format("[QuarkCI] 平台：{0}  压缩：{1}  清空构建：{2}",
                settings.TargetPlatform, settings.Compression, settings.CleanBuild));
            Debug.Log(string.Format("[QuarkCI] 远端：{0} -> {1}",
                settings.GetExpandedRemoteLoadUrl(), QuarkAssetBuilderV2.GetRemoteOutputPath(settings, QuarkAssetBuilderV2.GetProjectRoot())));
        }

        static void CopyReport(string[] args, string reportPath)
        {
            var destination = GetArg(args, "-quarkReportPath", null);
            if (string.IsNullOrEmpty(destination))
                return;
            try
            {
                if (!File.Exists(reportPath))
                    return;
                var folder = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
                    Directory.CreateDirectory(folder);
                File.Copy(reportPath, destination, true);
                Debug.Log("[QuarkCI] 已复制构建报告到：" + destination);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuarkCI] 复制构建报告失败：" + e.Message);
            }
        }

        static string GetArg(string[] args, string name, string fallback)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return fallback;
        }
    }
}
